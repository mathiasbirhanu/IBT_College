namespace AddisEats.Api.Services.AuthServices;

public enum AuthFailure
{
    InvalidPhoneNumber,
    InvalidEmail,
    InvalidPassword,
    DuplicatePhoneNumber,
    InvalidCredentials,
    InvalidRefreshToken,
    ExpiredRefreshToken,
    ReusedRefreshToken,
    UserNotFound,
    InvalidCurrentPassword
}

public sealed record AuthResult<T>(T? Value, AuthFailure? Failure)
{
    public static AuthResult<T> Success(T value) => new(value, null);

    public static AuthResult<T> Failed(AuthFailure failure) => new(default, failure);
}
