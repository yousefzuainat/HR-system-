using YousefZuaianatAPI.DTOs;
using YousefZuaianatAPI.Models;

namespace YousefZuaianatAPI.Services
{
    public interface IAuthServices
    {
        Task<AuthResponseDto> Register(CreateUserDto userDto);
        Task<AuthResponseDto> Login(LoginDto loginDto);
        Task<AuthResponseDto> RefreshTokenAsync(string token, string refreshToken);
        Task<AuthResponseDto> ForgotPassword(string email);
        Task<AuthResponseDto> ResetPassword(ResetPasswordDto dto);
        Task<AuthResponseDto> VerifyAccount(string email, string code);
    }
}