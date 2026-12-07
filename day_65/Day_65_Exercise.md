1. Notification Matrix (README.md)
Event Raised by API: OrderPlaced

Channel: Email (.eml outbox)

Recipient: Customer

Trigger Condition: Order persisted and OrderPlaced event published

Template / Payload: order-confirmed (HTML + plain text; ETB total, Addis time)

Idempotency Key: order-confirmed:{OrderId}:{EventId}

Event Raised by API: OrderPlaced

Channel: SMS

Recipient: Customer

Trigger Condition: Order persisted and customer has opted in / SMS enabled

Template / Payload: order-confirmed-sms (OrderId, ETB total, Addis time)

Idempotency Key: order-confirmed-sms:{OrderId}:{EventId}
2. IEmailSender, EmailMessage, and FileEmailSender
Add outbox/ to .gitignore so generated .eml files stay out of version control:

Code snippet
# Local email outbox
outbox/
C#
namespace Orders.Notifications;

public sealed record EmailMessage(
    string To,
    string Subject,
    string HtmlBody,
    string TextBody,
    string IdempotencyKey);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}
C#
using System.Globalization;
using System.Text;
using Orders.Notifications;

public sealed class FileEmailSender : IEmailSender
{
    private readonly string _outboxDirectory;
    private readonly string _fromAddress;

    public FileEmailSender(string outboxDirectory, string fromAddress = "orders@example.com")
    {
        _outboxDirectory = outboxDirectory;
        _fromAddress = fromAddress;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        Directory.CreateDirectory(_outboxDirectory);

        string boundary = $"BOUNDARY_{Guid.NewGuid():N}";
        string safeFileName = SanitizeFileName($"{DateTime.UtcNow:yyyyMMddHHmmss}_{message.IdempotencyKey}.eml");
        string filePath = Path.Combine(_outboxDirectory, safeFileName);

        var eml = new StringBuilder();
        eml.AppendLine($"From: {_fromAddress}");
        eml.AppendLine($"To: {message.To}");
        eml.AppendLine($"Subject: {message.Subject}");
        eml.AppendLine($"X-Idempotency-Key: {message.IdempotencyKey}");
        eml.AppendLine("MIME-Version: 1.0");
        eml.AppendLine($"Content-Type: multipart/alternative; boundary=\"{boundary}\"");
        eml.AppendLine();
        eml.AppendLine($"--{boundary}");
        eml.AppendLine("Content-Type: text/plain; charset=utf-8");
        eml.AppendLine("Content-Transfer-Encoding: 8bit");
        eml.AppendLine();
        eml.AppendLine(message.TextBody);
        eml.AppendLine();
        eml.AppendLine($"--{boundary}");
        eml.AppendLine("Content-Type: text/html; charset=utf-8");
        eml.AppendLine("Content-Transfer-Encoding: 8bit");
        eml.AppendLine();
        eml.AppendLine(message.HtmlBody);
        eml.AppendLine();
        eml.AppendLine($"--{boundary}--");

        await File.WriteAllTextAsync(filePath, eml.ToString(), Encoding.UTF8, cancellationToken);
    }

    private static string SanitizeFileName(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }
        return name;
    }
}
3, 4 & 5. Order-Confirmed Template, HTML Encoding, ETB Formatting, and Addis Local Time
Seed a customer whose name contains a raw HTML tag (for example, Selam <img src=x onerror=alert(1)>) and encode HTML values with WebUtility.HtmlEncode while keeping plain text unescaped:

C#
using System.Globalization;
using System.Net;
using Orders.Notifications;

public sealed record Customer(Guid Id, string FullName, string Email);

public sealed record OrderConfirmationModel(
    string OrderNumber,
    Customer Customer,
    decimal TotalAmount,
    DateTimeOffset PlacedOnUtc,
    string IdempotencyKey);

public sealed class OrderConfirmedTemplateRenderer
{
    private static readonly TimeZoneInfo AddisTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa");

    private static readonly CultureInfo EtbCulture = new("am-ET");

    public EmailMessage Render(OrderConfirmationModel model)
    {
        string encodedCustomerName = WebUtility.HtmlEncode(model.Customer.FullName);
        string encodedOrderNumber = WebUtility.HtmlEncode(model.OrderNumber);

        string formattedTotal = FormatEtb(model.TotalAmount);
        DateTimeOffset addisTime = TimeZoneInfo.ConvertTime(model.PlacedOnUtc, AddisTimeZone);
        string formattedAddisTime = addisTime.ToString("yyyy-MM-dd HH:mm 'EAT'", CultureInfo.InvariantCulture);

        string subject = $"Order {model.OrderNumber} Confirmed";

        string textBody = $"""
            Hello {model.Customer.FullName},

            Your order {model.OrderNumber} is confirmed.
            Total: {formattedTotal}
            Placed on (Addis local time): {formattedAddisTime}
            """;

        string htmlBody = $"""
            <!doctype html>
            <html>
              <body>
                <p>Hello {encodedCustomerName},</p>
                <p>Your order <strong>{encodedOrderNumber}</strong> is confirmed.</p>
                <ul>
                  <li><strong>Total:</strong> {WebUtility.HtmlEncode(formattedTotal)}</li>
                  <li><strong>Placed on (Addis local time):</strong> {WebUtility.HtmlEncode(formattedAddisTime)}</li>
                </ul>
              </body>
            </html>
            """;

        return new EmailMessage(
            To: model.Customer.Email,
            Subject: subject,
            HtmlBody: htmlBody,
            TextBody: textBody,
            IdempotencyKey: model.IdempotencyKey);
    }

    public static string FormatEtb(decimal amount)
    {
        var nfi = (NumberFormatInfo)EtbCulture.NumberFormat.Clone();
        nfi.CurrencySymbol = "ETB ";
        nfi.CurrencyDecimalDigits = 2;
        return amount.ToString("C", nfi);
    }
}
Inspecting Unsafe vs. Safe Output
Before HTML encoding (encodedCustomerName = model.Customer.FullName):

HTML
<p>Hello Selam <img src=x onerror=alert(1)>,</p>
The raw <img> tag injects an executable DOM element into HTML consumers.

After HTML encoding (WebUtility.HtmlEncode(model.Customer.FullName)):

HTML
<p>Hello Selam &lt;img src=x onerror=alert(1)&gt;,</p>
Angle brackets and quotes are escaped to entities (&lt;, &gt;), preventing tag injection.

Sample .eml excerpt (TotalAmount = 1450m, PlacedOnUtc = 2026-12-07T19:15:00Z -> 2026-12-07 22:15 EAT):

Plaintext
--BOUNDARY_8f2c1a...
Content-Type: text/plain; charset=utf-8
Content-Transfer-Encoding: 8bit

Hello Selam <img src=x onerror=alert(1)>,

Your order ORD-1042 is confirmed.
Total: ETB 1,450.00
Placed on (Addis local time): 2026-12-07 22:15 EAT

--BOUNDARY_8f2c1a...
Content-Type: text/html; charset=utf-8
Content-Transfer-Encoding: 8bit

<!doctype html>
<html>
  <body>
    <p>Hello Selam &lt;img src=x onerror=alert(1)&gt;,</p>
    <p>Your order <strong>ORD-1042</strong> is confirmed.</p>
    <ul>
      <li><strong>Total:</strong> ETB 1,450.00</li>
      <li><strong>Placed on (Addis local time):</strong> 2026-12-07 22:15 EAT</li>
    </ul>
  </body>
</html>
6. Retry with Exponential Backoff & Idempotency Key
Wrap IEmailSender in a resilient decorator that tracks processed IdempotencyKey values and retries transient TimeoutException failures with exponential backoff:

C#
using System.Collections.Concurrent;
using Orders.Notifications;

public sealed class RetryingIdempotentEmailSender : IEmailSender
{
    private readonly IEmailSender _inner;
    private readonly ConcurrentDictionary<string, byte> _completedKeys = new();
    private readonly int _maxAttempts;
    private readonly TimeSpan _baseDelay;

    public RetryingIdempotentEmailSender(
        IEmailSender inner,
        int maxAttempts = 4,
        TimeSpan? baseDelay = null)
    {
        _inner = inner;
        _maxAttempts = maxAttempts;
        _baseDelay = baseDelay ?? TimeSpan.FromMilliseconds(100);
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (_completedKeys.ContainsKey(message.IdempotencyKey))
        {
            return;
        }

        for (int attempt = 1; attempt <= _maxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await _inner.SendAsync(message, cancellationToken);
                _completedKeys.TryAdd(message.IdempotencyKey, 0);
                return;
            }
            catch (TimeoutException) when (attempt < _maxAttempts)
            {
                double multiplier = Math.Pow(2, attempt - 1);
                TimeSpan delay = TimeSpan.FromMilliseconds(_baseDelay.TotalMilliseconds * multiplier);
                await Task.Delay(delay, cancellationToken);
            }
        }
    }
}
Simulating Timeouts on Attempts 1 and 2
C#
// Inner sender that times out on attempts 1 and 2, then delegates to FileEmailSender
var fileSender = new FileEmailSender(Path.Combine(AppContext.BaseDirectory, "outbox"));
int attempts = 0;

var flakySender = new FlakyEmailSender(fileSender, onAttempt: () =>
{
    attempts++;
    if (attempts <= 2)
    {
        throw new TimeoutException($"Simulated gateway timeout on attempt {attempts}.");
    }
});

var sender = new RetryingIdempotentEmailSender(flakySender, maxAttempts: 4, baseDelay: TimeSpan.FromMilliseconds(50));
var message = renderer.Render(seededOrder);

await sender.SendAsync(message);
// Result: attempts == 3, 2 exponential backoff pauses (50ms, 100ms), and exactly 1 .eml file in outbox/.
7. OrderPlaced Event & Decoupled Handler (OrderService Has Zero Email References)
C#
namespace Orders.Domain;

public sealed record OrderPlacedEvent(
    Guid EventId,
    Guid OrderId,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    string CustomerEmail,
    decimal TotalAmount,
    DateTimeOffset PlacedOnUtc);

public interface IEventPublisher
{
    Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default);
}

public interface IOrderRepository
{
    Task SaveAsync(OrderRecord order, CancellationToken cancellationToken = default);
}

public sealed record OrderRecord(
    Guid Id,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    string CustomerEmail,
    decimal TotalAmount,
    DateTimeOffset PlacedOnUtc);

public sealed class OrderService
{
    private readonly IOrderRepository _repository;
    private readonly IEventPublisher _publisher;

    public OrderService(IOrderRepository repository, IEventPublisher publisher)
    {
        _repository = repository;
        _publisher = publisher;
    }

    public async Task<Guid> PlaceOrderAsync(
        string orderNumber,
        Guid customerId,
        string customerName,
        string customerEmail,
        decimal totalAmount,
        DateTimeOffset placedOnUtc,
        CancellationToken cancellationToken = default)
    {
        var order = new OrderRecord(
            Id: Guid.NewGuid(),
            OrderNumber: orderNumber,
            CustomerId: customerId,
            CustomerName: customerName,
            CustomerEmail: customerEmail,
            TotalAmount: totalAmount,
            PlacedOnUtc: placedOnUtc);

        await _repository.SaveAsync(order, cancellationToken);

        await _publisher.PublishAsync(
            new OrderPlacedEvent(
                EventId: Guid.NewGuid(),
                OrderId: order.Id,
                OrderNumber: order.OrderNumber,
                CustomerId: order.CustomerId,
                CustomerName: order.CustomerName,
                CustomerEmail: order.CustomerEmail,
                TotalAmount: order.TotalAmount,
                PlacedOnUtc: order.PlacedOnUtc),
            cancellationToken);

        return order.Id;
    }
}
Outside OrderService, a dedicated event handler subscribes to OrderPlacedEvent and invokes IEmailSender:

C#
using Orders.Domain;
using Orders.Notifications;

public sealed class OrderPlacedEmailHandler
{
    private readonly OrderConfirmedTemplateRenderer _renderer;
    private readonly IEmailSender _emailSender;

    public OrderPlacedEmailHandler(OrderConfirmedTemplateRenderer renderer, IEmailSender emailSender)
    {
        _renderer = renderer;
        _emailSender = emailSender;
    }

    public Task HandleAsync(OrderPlacedEvent evt, CancellationToken cancellationToken = default)
    {
        var customer = new Customer(evt.CustomerId, evt.CustomerName, evt.CustomerEmail);
        var model = new OrderConfirmationModel(
            OrderNumber: evt.OrderNumber,
            Customer: customer,
            TotalAmount: evt.TotalAmount,
            PlacedOnUtc: evt.PlacedOnUtc,
            IdempotencyKey: $"order-confirmed:{evt.OrderId}:{evt.EventId}");

        EmailMessage message = _renderer.Render(model);
        return _emailSender.SendAsync(message, cancellationToken);
    }
}
OrderService imports only Orders.Domain and has no reference to IEmailSender, EmailMessage, .eml, or Orders.Notifications.

8. Order-Confirmed SMS Body & Character Count
SMS Body:

Plaintext
Order #ORD-1042 confirmed for Selam (ETB 1,450.00) placed 2026-12-07 22:15 EAT. Thank you for shopping with us!
Character count: 111 characters (fits within a single 160-character GSM-7 SMS segment).

In Amharic, Ethiopic script forces UCS-2/UTF-16 encoding instead of 7-bit GSM-7, cutting single-SMS capacity from 160 to 70 characters (or 67 per part for multipart SMS) and increasing segment count even for shorter messages.

