using FocusUp.Infrastructure.Repositories;
using FocusUp.Application.Services;
using System;
using System.IO;
using FocusUp.Domain.Models;
using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace FocusUp.Application.Services.Auth
{
    public class AuthService
    {
        private readonly UserRepository _userRepository;
        private readonly UserStatsRepository _userStatsRepository;
        private readonly JwtTokenService _jwtTokenService;
        private readonly PasswordHasher _passwordHasher;
        private readonly UserRefreshTokenRepository _userRefreshTokenRepository;

        private readonly DatabaseConnection _databaseConnection;

        public AuthService(UserRepository userRepository, UserStatsRepository userStatsRepository, JwtTokenService jwtTokenService, PasswordHasher passwordHasher, DatabaseConnection databaseConnection, UserRefreshTokenRepository userRefreshTokenRepository)
        {
            _userRepository = userRepository;
            _userStatsRepository = userStatsRepository;
            _jwtTokenService = jwtTokenService;
            _passwordHasher = passwordHasher;
            _userRefreshTokenRepository = userRefreshTokenRepository;

            _databaseConnection = databaseConnection;
        }

        public (string AccessToken, UserRefreshToken RefreshToken, string PlainToken) Login(string usernameOrEmail, string password)
        {
            User? user = _userRepository.GetByEmail(usernameOrEmail) ?? _userRepository.GetByUsername(usernameOrEmail);
            if (user == null)
            {
                _passwordHasher.VerifyUnknownUser(password);
                throw new UnauthorizedAccessException("Invalid credentials.");
            }

            if (!_passwordHasher.PasswordVerify(password, user.PasswordHash, out bool needsUpgrade))
                throw new UnauthorizedAccessException("Invalid credentials.");

            string? upgradedHash = needsUpgrade
                ? _passwordHasher.PasswordHashing(password)
                : null;

            string plain = GenerateSecureToken();
            var refresh = new UserRefreshToken(user.Id, HashToken(plain), DateTime.UtcNow.AddDays(30));
            // Prevent creating a new session from credentials invalidated by a concurrent reset.
            if (!_userRefreshTokenRepository.TryCreateSession(refresh, user.PasswordHash, upgradedHash))
                throw new UnauthorizedAccessException("Invalid credentials.");

            return (_jwtTokenService.CreateToken(user, refresh.SessionId), refresh, plain);
        }

        public int Register(string username, string email, string password)
        {
            if (_userRepository.ExistsByUsername(username))
                throw new InvalidDataException("Username already exists");
            if (_userRepository.ExistsByEmail(email))
                throw new InvalidDataException("Email already exists");

            var passwordHash = _passwordHasher.PasswordHashing(password);

            User user = new(username, email, passwordHash);

            using var connection = _databaseConnection.CreateOpenConnection();
            using var transaction = connection.BeginTransaction();

            int userId;
            try
            {
                userId = _userRepository.Insert(user, connection, transaction);

                UserStats userStats = new(userId);
                _userStatsRepository.Insert(userStats, connection, transaction);

                transaction.Commit();
                return userId;
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        public (UserRefreshToken Token, string PlainToken)? RotateRefreshToken(string refreshToken)
        {
            if (!IsRefreshTokenFormat(refreshToken))
                return null;

            var plain = GenerateSecureToken();
            var next = _userRefreshTokenRepository.TryRotate(HashToken(refreshToken), HashToken(plain));
            return next == null ? null : (next, plain);
        }

        public void RevokeRefreshToken(string refreshToken)
        {
            if (IsRefreshTokenFormat(refreshToken))
                _userRefreshTokenRepository.RevokeByHash(HashToken(refreshToken));
        }

        public void RevokeSession(string sessionId, int userId) =>
            _userRefreshTokenRepository.RevokeSession(sessionId, userId);

        private static bool IsRefreshTokenFormat(string token) =>
            token.Length == 86 &&
            token.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

        private static string GenerateSecureToken()
        {
            var randomBytes = new byte[64];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(randomBytes);
            return Base64UrlEncoder.Encode(randomBytes);
        }

        private static string HashToken(string token)
        {
            var bytes = Encoding.UTF8.GetBytes(token);
            var hash = SHA256.HashData(bytes);
            return Convert.ToHexString(hash);
        }
    }
}
