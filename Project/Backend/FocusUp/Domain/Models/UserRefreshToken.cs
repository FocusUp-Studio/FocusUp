using System;

namespace FocusUp.Domain.Models
{
    public class UserRefreshToken : BaseModel
    {
        public int UserId { get; private set; }
        public string TokenHash { get; private set; }
        public string SessionId { get; private set; }
        public DateTime ExpiresAt { get; private set; }
        public DateTime? RevokedAt { get; private set; }

        public UserRefreshToken(int id, int userId, string tokenHash, DateTime createdAt, DateTime expiresAt, DateTime? revokedAt = null, string? sessionId = null)
        {
            Id = id;
            UserId = userId;
            TokenHash = tokenHash;
            SessionId = sessionId ?? Guid.NewGuid().ToString("N");
            ExpiresAt = expiresAt;
            RevokedAt = revokedAt;
            CreatedAt = createdAt;
        }

        public UserRefreshToken(int userId, string tokenHash, DateTime expiresAt, string? sessionId = null)
        {
            UserId = userId;
            TokenHash = tokenHash;
            SessionId = sessionId ?? Guid.NewGuid().ToString("N");
            ExpiresAt = expiresAt;
        }

        public void SetRevokedAt(DateTime date) => RevokedAt = date;

        public bool IsRevoked() => RevokedAt != null;

        public bool IsExpired() => ExpiresAt <= DateTime.UtcNow;

        public bool IsActive() => !IsRevoked() && !IsExpired();
    }
}
