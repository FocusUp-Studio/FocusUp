using FocusUp.Application.DTOs;
using FocusUp.Application.Services;
using FocusUp.Application.Services.Auth;
using FocusUp.Domain.Models;
using FocusUp.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;

namespace FocusUp.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private const string RefreshCookie = "__Host-focusup-refresh";
        private const string LegacyRefreshCookie = "refreshToken";
        private readonly AuthRequestThrottle _throttle;
        private readonly AuthService _authService;
        private readonly UserRepository _userRepository;
        private readonly JwtTokenService _jwtTokenService;
        private readonly PasswordResetService _passwordResetService;

        public AuthController(AuthService authService, UserRepository userRepository, JwtTokenService jwtTokenService, PasswordResetService passwordResetService, AuthRequestThrottle throttle)
        {
            _authService = authService;
            _userRepository = userRepository;
            _jwtTokenService = jwtTokenService;
            _passwordResetService = passwordResetService;
            _throttle = throttle;
        }

        [AllowAnonymous]
        [EnableRateLimiting("registration")]
        [HttpPost("register")]
        public IActionResult Register([FromBody] RegisterRequest registerRequest)
        {
            if (!_throttle.TryRegister(registerRequest.Email))
                return TooManyAttempts(600);
            try
            {
                int userId = _authService.Register(registerRequest.Username, registerRequest.Email, registerRequest.Password);
                return StatusCode(201, userId);
            }
            catch (InvalidDataException)
            {
                return Conflict(new { message = "Registration could not be completed. Please verify your details." });
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteExtendedErrorCode == 2067)
            {
                return Conflict(new { message = "Registration could not be completed. Please verify your details." });
            }
            catch (Exception)
            {
                return StatusCode(500, "An unexpected error has occurred.");
            }
        }

        [AllowAnonymous]
        [EnableRateLimiting("login")]
        [HttpPost("login")]
        [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
        public IActionResult Login([FromBody] LoginRequest loginRequest)
        {
            if (!_throttle.TryBeginLogin(loginRequest.UsernameOrEmail, out var authenticated))
                return TooManyAttempts(60);
            try
            {
                var (token, refreshToken, plainToken) = _authService.Login(
                    loginRequest.UsernameOrEmail, loginRequest.Password);
                AppendRefreshCookie(plainToken, refreshToken.ExpiresAt);
                authenticated();
                return Ok(new LoginResponse(token));
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
            catch (Exception)
            {
                return StatusCode(500, "An unexpected error has occurred.");
            }
        }

        [Authorize]
        [HttpGet("me")]
        public IActionResult Me()
        {
            var userIdClaim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

            if (!int.TryParse(userIdClaim, out int userId)) return Unauthorized();

            User? user = _userRepository.GetById(userId);
            if (user == null) return NotFound();

            return StatusCode(200, new { user.Id, user.Email, user.Username });
        }

        [Authorize]
        [HttpDelete("me")]
        public IActionResult DeleteUser()
        {
            var userIdClaim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            if (!int.TryParse(userIdClaim, out int userId)) return Unauthorized();

            User? user = _userRepository.GetById(userId);
            if (user == null) return NotFound();

            try
            {
                _userRepository.Delete(user.Id);
                DeleteRefreshCookies();
                return Ok();
            }
            catch (Exception)
            {
                return StatusCode(500, "An unexpected error has occurred.");
            }
        }

        [AllowAnonymous]
        [EnableRateLimiting("refresh")]
        [HttpPost("refresh")]
        [ProducesResponseType(typeof(RefreshResponse), StatusCodes.Status200OK)]
        public IActionResult Refresh()
        {
            var oldToken = Request.Cookies[RefreshCookie] ?? Request.Cookies[LegacyRefreshCookie];
            if (string.IsNullOrEmpty(oldToken))
                return Unauthorized("Invalid refresh token");

            var rotation = _authService.RotateRefreshToken(oldToken);
            if (rotation == null)
                return Unauthorized("Invalid refresh token");

            var (refreshToken, plainToken) = rotation.Value;
            var user = _userRepository.GetById(refreshToken.UserId);
            if (user == null)
                return Unauthorized("Invalid refresh token");

            var newAccessToken = _jwtTokenService.CreateToken(user, refreshToken.SessionId);
            AppendRefreshCookie(plainToken, refreshToken.ExpiresAt);
            return Ok(new RefreshResponse(newAccessToken));
        }

        [AllowAnonymous]
        [EnableRateLimiting("refresh")]
        [HttpPost("logout")]
        public IActionResult Logout()
        {
            try
            {
                foreach (var name in new[] { RefreshCookie, LegacyRefreshCookie })
                {
                    var token = Request.Cookies[name];
                    if (!string.IsNullOrEmpty(token))
                        _authService.RevokeRefreshToken(token);
                }
                // A valid bearer identifies the active family even if the browser
                // blocked the refresh cookie. Never trust unauthenticated claims.
                var sessionId = User.FindFirst("sid")?.Value;
                if (User.Identity?.IsAuthenticated == true &&
                    Guid.TryParseExact(sessionId, "N", out _) &&
                    int.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out int userId))
                    _authService.RevokeSession(sessionId!, userId);
                DeleteRefreshCookies();
                return Ok();
            }
            catch (Exception)
            {
                return StatusCode(500, "An unexpected error has occurred.");
            }
        }

        private IActionResult TooManyAttempts(int retryAfterSeconds)
        {
            Response.Headers.RetryAfter = retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests, new { message = "Please try again later." });
        }

        private void AppendRefreshCookie(string value, DateTime expiresAt)
        {
            var options = RefreshCookieOptions();
            options.Expires = new DateTimeOffset(DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc));
            Response.Cookies.Append(RefreshCookie, value, options);
            if (Request.Cookies.ContainsKey(LegacyRefreshCookie))
                Response.Cookies.Delete(LegacyRefreshCookie, RefreshCookieOptions());
        }

        private void DeleteRefreshCookies()
        {
            Response.Cookies.Delete(RefreshCookie, RefreshCookieOptions());
            Response.Cookies.Delete(LegacyRefreshCookie, RefreshCookieOptions());
        }

        private static CookieOptions RefreshCookieOptions() => new()
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.None,
            Path = "/"
        };

        [AllowAnonymous]
        [EnableRateLimiting("password-forgot")]
        [HttpPost("forgot-password")]
        [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
        public IActionResult ForgotPassword([FromBody] ForgotPasswordRequest request)
        {
            if (!_throttle.TryForgotPassword(request.Email))
                return TooManyAttempts(900);
            if (!_passwordResetService.RequestReset(request.Email))
            {
                return StatusCode(503, new
                {
                    message = "Bitte versuche es später erneut."
                });
            }

            return Ok(new MessageResponse("Falls ein Konto mit der E-Mail-Adresse existiert, erhälst du einen Link zum zurücksetzen."));
        }

        [AllowAnonymous]
        [EnableRateLimiting("password-reset")]
        [HttpPost("reset-password")]
        [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
        public IActionResult ResetPassword([FromBody] ResetPasswordRequest request)
        {
            bool success = _passwordResetService.ResetPassword(request.Token, request.NewPassword);

            if (!success)
            {
                return BadRequest(new
                {
                    message = "Der Link ist ungültig oder abgelaufen."
                });
            }

            return Ok(new MessageResponse("Dein Passwort wurde geändert."));
        }
    }
}
