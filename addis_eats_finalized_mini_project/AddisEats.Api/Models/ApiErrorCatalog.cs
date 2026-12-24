namespace AddisEats.Api.Models;

public sealed record ApiErrorDefinition(
    string Code,
    int StatusCode,
    string Title,
    string Message);

/// <summary>
/// The single catalogue of HTTP error codes the API can produce. Every code
/// maps to one status, one title, and one generic message; no code exposes
/// exception text, stack traces, or storage paths.
/// </summary>
public static class ApiErrorCatalog
{
    // Generic / transport
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string RouteNotFound = "ROUTE_NOT_FOUND";
    public const string MethodNotAllowed = "METHOD_NOT_ALLOWED";
    public const string PayloadTooLarge = "PAYLOAD_TOO_LARGE";
    public const string UnsupportedMediaType = "UNSUPPORTED_MEDIA_TYPE";
    public const string RateLimited = "RATE_LIMITED";
    public const string InternalError = "INTERNAL_ERROR";

    // Authentication
    public const string DuplicatePhoneNumber = "DUPLICATE_PHONE_NUMBER";
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
    public const string InvalidRefreshToken = "INVALID_REFRESH_TOKEN";
    public const string RefreshTokenExpired = "REFRESH_TOKEN_EXPIRED";
    public const string RefreshTokenReused = "REFRESH_TOKEN_REUSED";
    public const string InvalidCurrentPassword = "INVALID_CURRENT_PASSWORD";

    // Catalog, orders, couriers
    public const string RestaurantNotFound = "RESTAURANT_NOT_FOUND";
    public const string RestaurantNotAcceptingOrders = "RESTAURANT_NOT_ACCEPTING_ORDERS";
    public const string MenuItemNotFound = "MENU_ITEM_NOT_FOUND";
    public const string MenuItemPhotoNotFound = "MENU_ITEM_PHOTO_NOT_FOUND";
    public const string OrderNotFound = "ORDER_NOT_FOUND";
    public const string DeliveryConfirmationNotFound = "DELIVERY_CONFIRMATION_NOT_FOUND";
    public const string InvalidOrderItems = "INVALID_ORDER_ITEMS";
    public const string InvalidCourierAccount = "INVALID_COURIER_ACCOUNT";

    // Uploads
    public const string FileSizeInvalid = "FILE_SIZE_INVALID";
    public const string FileExtensionNotAllowed = "FILE_EXTENSION_NOT_ALLOWED";
    public const string FileContentTypeNotAllowed = "FILE_CONTENT_TYPE_NOT_ALLOWED";
    public const string FileSignatureMismatch = "FILE_SIGNATURE_MISMATCH";

    private static readonly IReadOnlyDictionary<string, ApiErrorDefinition> Definitions =
        new Dictionary<string, ApiErrorDefinition>(StringComparer.Ordinal)
        {
            [ValidationFailed] = new(
                ValidationFailed,
                StatusCodes.Status400BadRequest,
                "Validation failed.",
                "One or more fields are invalid."),
            [Unauthorized] = new(
                Unauthorized,
                StatusCodes.Status401Unauthorized,
                "Unauthorized.",
                "A valid bearer access token is required."),
            [Forbidden] = new(
                Forbidden,
                StatusCodes.Status403Forbidden,
                "Forbidden.",
                "The authenticated account is not permitted to perform this operation."),
            [RouteNotFound] = new(
                RouteNotFound,
                StatusCodes.Status404NotFound,
                "Route not found.",
                "No endpoint matches the requested route."),
            [MethodNotAllowed] = new(
                MethodNotAllowed,
                StatusCodes.Status405MethodNotAllowed,
                "Method not allowed.",
                "The HTTP method is not supported for this route."),
            [PayloadTooLarge] = new(
                PayloadTooLarge,
                StatusCodes.Status413PayloadTooLarge,
                "Request body too large.",
                "The request body exceeds the allowed size."),
            [UnsupportedMediaType] = new(
                UnsupportedMediaType,
                StatusCodes.Status415UnsupportedMediaType,
                "Unsupported media type.",
                "The request content type is not supported for this endpoint."),
            [RateLimited] = new(
                RateLimited,
                StatusCodes.Status429TooManyRequests,
                "Too many requests.",
                "Please try again later."),
            [InternalError] = new(
                InternalError,
                StatusCodes.Status500InternalServerError,
                "An unexpected error occurred.",
                "The server could not process the request."),
            [DuplicatePhoneNumber] = new(
                DuplicatePhoneNumber,
                StatusCodes.Status409Conflict,
                "Account already exists.",
                "An account already uses this phone number."),
            [InvalidCredentials] = new(
                InvalidCredentials,
                StatusCodes.Status401Unauthorized,
                "Invalid credentials.",
                "The supplied credentials could not be verified."),
            [InvalidRefreshToken] = new(
                InvalidRefreshToken,
                StatusCodes.Status401Unauthorized,
                "Invalid refresh token.",
                "The refresh token is invalid."),
            [RefreshTokenExpired] = new(
                RefreshTokenExpired,
                StatusCodes.Status401Unauthorized,
                "Expired refresh token.",
                "The refresh token has expired."),
            [RefreshTokenReused] = new(
                RefreshTokenReused,
                StatusCodes.Status401Unauthorized,
                "Refresh token already used.",
                "This refresh token has already been used."),
            [InvalidCurrentPassword] = new(
                InvalidCurrentPassword,
                StatusCodes.Status400BadRequest,
                "The password change request is invalid.",
                "The current password is incorrect."),
            [RestaurantNotFound] = new(
                RestaurantNotFound,
                StatusCodes.Status404NotFound,
                "Restaurant not found.",
                "No restaurant exists with the supplied identifier."),
            [RestaurantNotAcceptingOrders] = new(
                RestaurantNotAcceptingOrders,
                StatusCodes.Status409Conflict,
                "Restaurant is not accepting orders.",
                "Choose a restaurant that is currently accepting orders."),
            [MenuItemNotFound] = new(
                MenuItemNotFound,
                StatusCodes.Status404NotFound,
                "Menu item not found.",
                "No menu item exists with the supplied identifier."),
            [MenuItemPhotoNotFound] = new(
                MenuItemPhotoNotFound,
                StatusCodes.Status404NotFound,
                "Menu item photograph not found.",
                "No public photograph exists for this menu item."),
            [OrderNotFound] = new(
                OrderNotFound,
                StatusCodes.Status404NotFound,
                "Order not found.",
                "No order exists with the supplied identifier."),
            [DeliveryConfirmationNotFound] = new(
                DeliveryConfirmationNotFound,
                StatusCodes.Status404NotFound,
                "Delivery confirmation not found.",
                "No delivery confirmation exists for this order."),
            [InvalidOrderItems] = new(
                InvalidOrderItems,
                StatusCodes.Status400BadRequest,
                "The order request is invalid.",
                "An order must contain between 1 and 20 items and no more than 20 total portions."),
            [InvalidCourierAccount] = new(
                InvalidCourierAccount,
                StatusCodes.Status400BadRequest,
                "The courier assignment is invalid.",
                "The supplied account is not a provisioned Courier."),
            [FileSizeInvalid] = new(
                FileSizeInvalid,
                StatusCodes.Status400BadRequest,
                "Invalid file size.",
                "The file must be non-empty and no larger than 5 MiB."),
            [FileExtensionNotAllowed] = new(
                FileExtensionNotAllowed,
                StatusCodes.Status422UnprocessableEntity,
                "File extension not allowed.",
                "Only JPEG, PNG, and WebP files are allowed."),
            [FileContentTypeNotAllowed] = new(
                FileContentTypeNotAllowed,
                StatusCodes.Status415UnsupportedMediaType,
                "File content type not allowed.",
                "The declared file content type does not match an allowed image type."),
            [FileSignatureMismatch] = new(
                FileSignatureMismatch,
                StatusCodes.Status422UnprocessableEntity,
                "File contents do not match the declared image type.",
                "The file contents do not match the declared image type.")
        };

    public static ApiErrorDefinition? TryGet(string code) =>
        Definitions.TryGetValue(code, out var definition) ? definition : null;

    public static ApiErrorDefinition Get(string code) =>
        TryGet(code) ?? throw new ArgumentOutOfRangeException(nameof(code), "Unknown API error code.");

    public static IReadOnlyCollection<ApiErrorDefinition> All => Definitions.Values.ToArray();
}
