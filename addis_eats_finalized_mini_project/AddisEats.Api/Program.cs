using AddisEats.Api.Filters;
using AddisEats.Api.Jobs;
using AddisEats.Api.Middleware;
using AddisEats.Api.Models;
using AddisEats.Api.Models.Identity;
using AddisEats.Api.Authorization;
using AddisEats.Api.Hubs;
using AddisEats.Api.Notifications;
using AddisEats.Api.Notifications.Channels;
using AddisEats.Api.Notifications.Events;
using AddisEats.Api.Notifications.Outbox;
using AddisEats.Api.Notifications.Preferences;
using AddisEats.Api.Notifications.Templates;
using AddisEats.Api.Notifications.Workers;
using AddisEats.Api.Services.AuthServices;
using AddisEats.Api.Services.ComplaintServices;
using AddisEats.Api.Services.OrderServices;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using AddisEats.Api.Services.RestaurantServices;
using AddisEats.Api.Services.MenuItemServices;
using AddisEats.Api.Services.FileStorage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.OpenApi;
using Microsoft.IdentityModel.Tokens;
using System.Globalization;
using System.Reflection;
using System.Threading.RateLimiting;
using System.Text.Json;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
var authTokenSettings = AuthTokenSettings.FromConfiguration(builder.Configuration, builder.Environment);
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? [];
var uploadRootPath = builder.Configuration["FileStorage:RootPath"];
if (string.IsNullOrWhiteSpace(uploadRootPath))
{
    var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    uploadRootPath = Path.Combine(
        string.IsNullOrWhiteSpace(localApplicationData)
            ? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            : localApplicationData,
        "AddisEats",
        "uploads");
}

var notificationOutputPath = builder.Configuration["Notifications:FileOutputDirectory"];
if (string.IsNullOrWhiteSpace(notificationOutputPath))
{
    var notificationLocalApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    notificationOutputPath = Path.Combine(
        string.IsNullOrWhiteSpace(notificationLocalApplicationData)
            ? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            : notificationLocalApplicationData,
        "AddisEats",
        "notifications");
}

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = FileUploadPolicy.MaxRequestBytes;
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddControllers(options =>
{
    options.Filters.Add<AuditActionFilter>();
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
})
.AddJsonOptions(options =>
{
    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
    options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    options.JsonSerializerOptions.Converters.Add(
        new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
});
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = ApiProblems.FromModelState(context.ModelState);
        return ApiProblems.ToResult(context.HttpContext, ApiErrorCatalog.ValidationFailed, errors);
    };
});
builder.Services.AddSingleton<ProblemDetailsFactory, ApiProblemDetailsFactory>();
builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        var retryAfter = context.Lease.TryGetMetadata(
            MetadataName.RetryAfter,
            out var retryAfterValue)
            ? retryAfterValue
            : TimeSpan.FromMinutes(1);
        var retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
        context.HttpContext.Response.Headers["Retry-After"] =
            retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        await ApiProblems.WriteAsync(
            context.HttpContext,
            ApiErrorCatalog.RateLimited,
            cancellationToken: cancellationToken);
    };

    // Permit limits keep the documented defaults (5 auth / 10 orders per
    // client IP per minute); configuration overrides exist so load test
    // harnesses can raise the ceiling without a code change.
    var authPermitLimit = builder.Configuration.GetValue("RateLimiting:Auth:PermitLimit", 5);
    var ordersPermitLimit = builder.Configuration.GetValue("RateLimiting:Orders:PermitLimit", 10);
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = authPermitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("orders", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = ordersPermitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSignalR();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Addis Eats API",
        Version = "v1",
        Description = "Authenticated restaurant, Ethiopian menu, order, and image-upload services for Addis Eats."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Enter a valid Addis Eats access token."
    });
    options.OperationFilter<BearerSecurityOperationFilter>();

    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    options.IncludeXmlComments(xmlPath);
});
builder.Services.AddSingleton<RestaurantStore>();
builder.Services.AddSingleton<IMenuItemService, MenuItemService>();
builder.Services.AddScoped<IRestaurantService, RestaurantService>();
builder.Services.AddSingleton<IOrderService, OrderService>();
builder.Services.AddMemoryCache();
builder.Services.Configure<ComplaintAiOptions>(
    builder.Configuration.GetSection(ComplaintAiOptions.SectionName));
builder.Services.AddHttpClient<OpenAiComplaintClient>((services, client) =>
{
    var options = services.GetRequiredService<IOptions<ComplaintAiOptions>>().Value;
    var timeoutSeconds = options.TimeoutSeconds > 0 ? options.TimeoutSeconds : 10;
    client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
});
builder.Services.AddSingleton<FakeAiClient>();
builder.Services.AddSingleton<IAiClient>(services =>
{
    var options = services.GetRequiredService<IOptions<ComplaintAiOptions>>().Value;
    IAiClient inner = options.UseFakeClient
        ? services.GetRequiredService<FakeAiClient>()
        : services.GetRequiredService<OpenAiComplaintClient>();
    return new CachingAiClient(
        inner,
        services.GetRequiredService<IMemoryCache>(),
        services.GetRequiredService<IOptions<ComplaintAiOptions>>(),
        services.GetRequiredService<ILogger<CachingAiClient>>());
});
builder.Services.AddSingleton<IComplaintService, ComplaintService>();
builder.Services.Configure<FileStorageOptions>(options => options.RootPath = uploadRootPath);
builder.Services.AddScoped<IFileStorage, LocalFileStorage>();
builder.Services.AddSingleton(authTokenSettings);
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<AuthService>();
builder.Services.AddSingleton<IAuthService>(services =>
    services.GetRequiredService<AuthService>());
builder.Services.AddSingleton<IUserNotificationDirectory>(services =>
    services.GetRequiredService<AuthService>());

// Notification pipeline: services raise events, the event worker applies the
// notification matrix into the outbox, the dispatcher feeds claimed messages
// into the bounded job queue, and the notification worker delivers each one
// inside its own DI scope with retries and dead-lettering.
builder.Services.Configure<NotificationOptions>(builder.Configuration.GetSection("Notifications"));
builder.Services.PostConfigure<NotificationOptions>(options =>
{
    if (string.IsNullOrWhiteSpace(options.FileOutputDirectory))
    {
        options.FileOutputDirectory = notificationOutputPath;
    }
});
builder.Services.AddSingleton<InMemoryDomainEventQueue>();
builder.Services.AddSingleton<IDomainEventPublisher>(services =>
    services.GetRequiredService<InMemoryDomainEventQueue>());
builder.Services.AddSingleton<IOutboxStore, InMemoryOutboxStore>();
builder.Services.AddSingleton<IDeadLetterStore, InMemoryDeadLetterStore>();
builder.Services.AddSingleton<INotificationPreferenceStore, InMemoryNotificationPreferenceStore>();
builder.Services.AddSingleton<NotificationTemplateRenderer>();
builder.Services.AddSingleton<NotificationContentBuilder>();

// Week 14 job system: a bounded Channel<JobWorkItem> queue as the process-wide
// handoff between deferred-work producers and consumers.
builder.Services.Configure<JobSystemOptions>(builder.Configuration.GetSection("Jobs"));
builder.Services.AddSingleton<BackgroundJobQueue>();
builder.Services.AddSingleton<IBackgroundJobQueue>(services =>
    services.GetRequiredService<BackgroundJobQueue>());

// The delivery graph (channels and their senders) is scoped: the
// NotificationWorker creates one DI scope per job and resolves the graph
// inside it, so no scoped service is ever captured by a long-lived worker.
if (string.Equals(
        builder.Configuration["Notifications:Email:SenderMode"],
        "Smtp",
        StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
}
else
{
    builder.Services.AddScoped<IEmailSender, FileEmailSender>();
}
builder.Services.AddScoped<ISmsSender, FileSmsSender>();
builder.Services.AddScoped<INotificationChannel, EmailNotificationChannel>();
builder.Services.AddScoped<INotificationChannel, SmsNotificationChannel>();
builder.Services.AddScoped<NotificationChannelRegistry>();
builder.Services.AddSingleton<DailyDigestComposer>();

// Scheduled jobs resolve the scoped scanner once per sweep run.
builder.Services.AddScoped<IOrphanedFileScanner, OrphanedFileScanner>();

builder.Services.AddHostedService<DomainEventWorker>();
builder.Services.AddHostedService<NotificationDispatcher>();
builder.Services.AddHostedService<NotificationWorker>();
builder.Services.AddHostedService<OrphanedFileSweeper>();
builder.Services.AddHostedService<DailyDigestWorker>();
builder.Services.AddHostedService<OrderStatusHubBroadcaster>();
builder.Services.AddSingleton<IAuthorizationHandler, OwnRestaurantRequirementHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, OrderAccessRequirementHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, AssignedCourierRequirementHandler>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.SaveToken = false;
        options.IncludeErrorDetails = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = authTokenSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = authTokenSettings.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = authTokenSettings.SigningKey,
            NameClaimType = "name",
            RoleClaimType = "role",
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        options.Events = new JwtBearerEvents
        {
            // SignalR WebSocket transports cannot send headers, so the access
            // token is read from the access_token query string — for /hubs
            // paths only. All other paths keep header-only authentication.
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) &&
                    context.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                await ApiProblems.WriteAsync(
                    context.HttpContext,
                    ApiErrorCatalog.Unauthorized,
                    cancellationToken: context.HttpContext.RequestAborted);
            },
            OnForbidden = async context =>
            {
                await ApiProblems.WriteAsync(
                    context.HttpContext,
                    ApiErrorCatalog.Forbidden,
                    cancellationToken: context.HttpContext.RequestAborted);
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
    options.AddPolicy("CreateOrder", policy =>
    {
        policy.RequireRole(nameof(UserRole.Customer));
        policy.RequireClaim("permission", "orders:create");
    });
    options.AddPolicy("OwnRestaurant", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new OwnRestaurantRequirement());
    });
    options.AddPolicy("OrderAccess", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new OrderAccessRequirement());
    });
    options.AddPolicy("AssignedCourier", policy =>
    {
        policy.RequireRole(nameof(UserRole.Courier));
        policy.AddRequirements(new AssignedCourierRequirement());
    });
});

var app = builder.Build();

app.UseMiddleware<GlobalExceptionMiddleware>();
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        context.Response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";
        context.Response.Headers.Remove("Server");
        return Task.CompletedTask;
    });

    await next();
});
app.Use(async (context, next) =>
{
    var requestPath = context.Request.Path.Value;
    if (requestPath is not null &&
        requestPath.StartsWith("/api/v1/orders/", StringComparison.OrdinalIgnoreCase) &&
        requestPath.EndsWith("/delivery-confirmations", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "private, no-store, no-cache, must-revalidate";
            context.Response.Headers.Pragma = "no-cache";
            context.Response.Headers.Expires = "0";
            return Task.CompletedTask;
        });
    }

    await next();
});
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseStatusCodePages(async statusCodeContext =>
{
    var httpContext = statusCodeContext.HttpContext;
    var statusCode = httpContext.Response.StatusCode;
    if (statusCode < 400)
    {
        return;
    }

    var code = statusCode switch
    {
        StatusCodes.Status400BadRequest => ApiErrorCatalog.ValidationFailed,
        StatusCodes.Status401Unauthorized => ApiErrorCatalog.Unauthorized,
        StatusCodes.Status403Forbidden => ApiErrorCatalog.Forbidden,
        StatusCodes.Status404NotFound => ApiErrorCatalog.RouteNotFound,
        StatusCodes.Status405MethodNotAllowed => ApiErrorCatalog.MethodNotAllowed,
        StatusCodes.Status413PayloadTooLarge => ApiErrorCatalog.PayloadTooLarge,
        StatusCodes.Status415UnsupportedMediaType => ApiErrorCatalog.UnsupportedMediaType,
        StatusCodes.Status429TooManyRequests => ApiErrorCatalog.RateLimited,
        _ => ApiErrorCatalog.InternalError
    };
    await ApiProblems.WriteAsync(
        httpContext,
        code,
        cancellationToken: httpContext.RequestAborted);
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.Use(async (context, next) =>
{
    var requestSizeFeature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
    var hasEndpointLimit = context.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>() is not null;
    if (requestSizeFeature is { IsReadOnly: false } && !hasEndpointLimit)
    {
        requestSizeFeature.MaxRequestBodySize = 2 * 1024 * 1024;
    }

    // Upload routes declare their multipart cap with [RequestSizeLimit]. When the
    // client sends a Content-Length above that cap, reject with 413 before any
    // endpoint logic runs. Without this pre-check, MVC's form reader converts
    // Kestrel's request-body-too-large exception into a generic 400, which
    // silently hid the documented 413 contract of the upload endpoints.
    if (hasEndpointLimit &&
        context.Request.ContentLength is long contentLength &&
        contentLength > FileUploadPolicy.MaxRequestBytes)
    {
        // Responding while a multi-megabyte body is still in flight makes Kestrel
        // abort the connection (the unread remainder is far past its drain limit),
        // and that reset can destroy the 413 response before the client parses it —
        // the client then sees a socket error instead of the documented status.
        // Drain the body first (bounded), then answer, so the 413 always lands.
        var bodySizeFeature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        var savedLimit = bodySizeFeature?.MaxRequestBodySize;
        if (bodySizeFeature is { IsReadOnly: false })
        {
            bodySizeFeature.MaxRequestBodySize = null;
        }

        try
        {
            var drainBuffer = new byte[81920];
            long drained = 0;
            long drainCapBytes = FileUploadPolicy.MaxRequestBytes + 1024 * 1024;
            int read;
            while ((read = await context.Request.Body.ReadAsync(drainBuffer)) > 0)
            {
                drained += read;
                if (drained > drainCapBytes)
                {
                    break; // abusive payload: stop draining and just reject
                }
            }
        }
        finally
        {
            if (bodySizeFeature is { IsReadOnly: false } && savedLimit.HasValue)
            {
                bodySizeFeature.MaxRequestBodySize = savedLimit;
            }
        }

        await ApiProblems.WriteAsync(
            context,
            ApiErrorCatalog.PayloadTooLarge,
            cancellationToken: context.RequestAborted);
        return;
    }

    await next();
});
app.UseMiddleware<RequestTimingMiddleware>();
app.UseCors("FrontendPolicy");
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Addis Eats API v1");
    });
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<OrderHub>("/hubs/orders");

app.Run();
