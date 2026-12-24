using AddisEats.Api.Models;
using AddisEats.Api.Models.Auth;

namespace AddisEats.Api.Services.AuthServices;

public interface IAuthService
{
    Result<AuthUserResponse> Register(RegisterRequest request);

    Result<TokenPairResponse> Login(LoginRequest request);

    Result<TokenPairResponse> Refresh(string refreshToken);

    Result<bool> Logout(string refreshToken);

    Result<AuthUserResponse> GetUser(Guid userId);

    Result<string> GetContactPhoneNumber(Guid userId);

    Result<int> ChangePassword(Guid userId, ChangePasswordRequest request);
}
