using AddisEats.Api.Models.Auth;

namespace AddisEats.Api.Services.AuthServices;

public interface IAuthService
{
    AuthResult<AuthUserResponse> Register(RegisterRequest request);

    AuthResult<TokenPairResponse> Login(LoginRequest request);

    AuthResult<TokenPairResponse> Refresh(string refreshToken);

    void Logout(string refreshToken);

    AuthUserResponse? GetUser(Guid userId);

    string? GetContactPhoneNumber(Guid userId);

    AuthResult<int> ChangePassword(Guid userId, ChangePasswordRequest request);
}
