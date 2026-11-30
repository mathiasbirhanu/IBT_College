using AddisEats.Api.Filters;
using AddisEats.Api.Middleware;
using AddisEats.Api.Models.Identity;
using AddisEats.Api.Authorization;
using AddisEats.Api.Services.AuthServices;
using AddisEats.Api.Services.OrderServices;
using AddisEats.Api.Services.RestaurantServices;
using AddisEats.Api.Services.MenuItemServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using Microsoft.IdentityModel.Tokens;
using System.Reflection;

var builder = WebApplication.CreateBuilder(args);
var authTokenSettings = AuthTokenSettings.FromConfiguration(builder.Configuration);

builder.Services.AddHttpContextAccessor();
builder.Services.AddControllers(options =>
{
    options.Filters.Add<AuditActionFilter>();
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Addis Eats API",
        Version = "v1",
        Description = "Authenticated restaurant, Ethiopian menu, and order services for Addis Eats."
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
builder.Services.AddSingleton<IMenuItemService, MenuItemService>();
builder.Services.AddSingleton<IRestaurantService, RestaurantService>();
builder.Services.AddSingleton<IOrderService, OrderService>();
builder.Services.AddSingleton(authTokenSettings);
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<IAuthService, AuthService>();
builder.Services.AddSingleton<IAuthorizationHandler, OwnRestaurantRequirementHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, OrderAccessRequirementHandler>();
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
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/problem+json";

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title = "Unauthorized.",
                    Detail = "A valid bearer access token is required.",
                    Instance = context.Request.Path
                };
                problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
                await context.Response.WriteAsJsonAsync(
                    problem,
                    options: null,
                    contentType: "application/problem+json",
                    cancellationToken: context.HttpContext.RequestAborted);
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/problem+json";

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Forbidden.",
                    Detail = "The authenticated account is not permitted to perform this operation.",
                    Instance = context.Request.Path
                };
                problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
                await context.Response.WriteAsJsonAsync(
                    problem,
                    options: null,
                    contentType: "application/problem+json",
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
});

var app = builder.Build();

app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseMiddleware<CorrelationIdMiddleware>();

app.UseHttpsRedirection();
app.UseRouting();
app.UseMiddleware<RequestTimingMiddleware>();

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

app.Run();
