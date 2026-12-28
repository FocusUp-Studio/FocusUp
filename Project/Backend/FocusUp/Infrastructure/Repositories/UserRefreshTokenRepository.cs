using FocusUp.Domain.Models;
using Microsoft.Data.Sqlite;
using System;

namespace FocusUp.Infrastructure.Repositories
{
    public class UserRefreshTokenRepository : BaseRepository<UserRefreshToken>
    {
        public UserRefreshTokenRepository(DatabaseConnection databaseConnection) : base(databaseConnection, RepositoryTable.UserRefreshToken)
        {
        }

        public override int Insert(UserRefreshToken userRefreshToken)
        {
            using var connection = _dbConnection.CreateOpenConnection();
            using var cmd = connection.CreateCommand();

            cmd.CommandText = @"INSERT INTO UserRefreshToken (user_id, token_hash, expires_at, session_id)
                                VALUES (@user_id, @token_hash, @expires_at, @session_id);
                                SELECT last_insert_rowid();";

            cmd.Parameters.AddWithValue("@user_id", userRefreshToken.UserId);
            cmd.Parameters.AddWithValue("@token_hash", userRefreshToken.TokenHash);
            cmd.Parameters.AddWithValue("@expires_at", userRefreshToken.ExpiresAt);
            cmd.Parameters.AddWithValue("@session_id", userRefreshToken.SessionId);

            var id = cmd.ExecuteScalar();

            return Convert.ToInt32(id);
        }

        public bool TryCreateSession(UserRefreshToken token, string verifiedPasswordHash, string? upgradedHash)
        {
            using var connection = _dbConnection.CreateOpenConnection();
            using var transaction = connection.BeginTransaction(deferred: false);
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT INTO UserRefreshToken (user_id, token_hash, expires_at, session_id)
                SELECT id, @token_hash, @expires_at, @session_id FROM User
                WHERE id = @user_id AND password_hash = @verified_hash
                RETURNING id;
                """;
            cmd.Parameters.AddWithValue("@user_id", token.UserId);
            cmd.Parameters.AddWithValue("@token_hash", token.TokenHash);
            cmd.Parameters.AddWithValue("@expires_at", token.ExpiresAt);
            cmd.Parameters.AddWithValue("@session_id", token.SessionId);
            cmd.Parameters.AddWithValue("@verified_hash", verifiedPasswordHash);
            var result = cmd.ExecuteScalar();
            if (result == null)
                return false;

            token.SetId(Convert.ToInt32(result));
            if (upgradedHash != null)
            {
                using var upgrade = connection.CreateCommand();
                upgrade.Transaction = transaction;
                upgrade.CommandText = "UPDATE User SET password_hash = @hash WHERE id = @user_id;";
                upgrade.Parameters.AddWithValue("@hash", upgradedHash);
                upgrade.Parameters.AddWithValue("@user_id", token.UserId);
                upgrade.ExecuteNonQuery();
            }
            transaction.Commit();
            return true;
        }

        // Claim the old token and create exactly one replacement in the same write
        // transaction. Even simultaneous refresh requests only get one winner.
        public UserRefreshToken? TryRotate(string oldHash, string newHash)
        {
            using var connection = _dbConnection.CreateOpenConnection();
            using var transaction = connection.BeginTransaction(deferred: false);
            var now = DateTime.UtcNow;
            using var claim = connection.CreateCommand();
            claim.Transaction = transaction;
            claim.CommandText = """
                UPDATE UserRefreshToken SET revoked_at = @now
                WHERE token_hash = @old_hash AND revoked_at IS NULL AND expires_at > @now
                    AND created_at > @idle_cutoff
                RETURNING user_id, expires_at, session_id;
                """;
            claim.Parameters.AddWithValue("@now", now);
            claim.Parameters.AddWithValue("@idle_cutoff", now.AddHours(-24));
            claim.Parameters.AddWithValue("@old_hash", oldHash);

            int userId;
            DateTime expiresAt;
            string sessionId;
            using (var reader = claim.ExecuteReader())
            {
                if (!reader.Read()) return null;
                userId = reader.GetInt32(0);
                // Rotation retains the original absolute session deadline.
                expiresAt = reader.GetDateTime(1);
                sessionId = reader.GetString(2);
                if (reader.Read()) throw new InvalidOperationException("Duplicate refresh token.");
            }

            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO UserRefreshToken (user_id, token_hash, expires_at, session_id)
                VALUES (@user_id, @new_hash, @expires_at, @session_id) RETURNING id;
                """;
            insert.Parameters.AddWithValue("@user_id", userId);
            insert.Parameters.AddWithValue("@new_hash", newHash);
            insert.Parameters.AddWithValue("@expires_at", expiresAt);
            insert.Parameters.AddWithValue("@session_id", sessionId);
            int id = Convert.ToInt32(insert.ExecuteScalar());
            transaction.Commit();
            return new UserRefreshToken(id, userId, newHash, now, expiresAt, sessionId: sessionId);
        }

        public void RevokeByHash(string tokenHash)
        {
            using var connection = _dbConnection.CreateOpenConnection();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                UPDATE UserRefreshToken SET revoked_at = @now
                WHERE revoked_at IS NULL AND EXISTS (
                    SELECT 1 FROM UserRefreshToken AS original
                    WHERE original.token_hash = @hash
                        AND original.session_id = UserRefreshToken.session_id
                        AND original.user_id = UserRefreshToken.user_id);
                """;
            cmd.Parameters.AddWithValue("@now", DateTime.UtcNow);
            cmd.Parameters.AddWithValue("@hash", tokenHash);
            cmd.ExecuteNonQuery();
        }

        public void RevokeSession(string sessionId, int userId)
        {
            using var connection = _dbConnection.CreateOpenConnection();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                UPDATE UserRefreshToken SET revoked_at = @now
                WHERE session_id = @session_id AND user_id = @user_id AND revoked_at IS NULL;
                """;
            cmd.Parameters.AddWithValue("@now", DateTime.UtcNow);
            cmd.Parameters.AddWithValue("@session_id", sessionId);
            cmd.Parameters.AddWithValue("@user_id", userId);
            cmd.ExecuteNonQuery();
        }

        public bool IsActiveForUser(string sessionId, int userId)
        {
            using var connection = _dbConnection.CreateOpenConnection();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                SELECT 1 FROM UserRefreshToken
                WHERE session_id = @session_id AND user_id = @user_id
                    AND revoked_at IS NULL AND expires_at > @now AND created_at > @idle_cutoff;
                """;
            cmd.Parameters.AddWithValue("@session_id", sessionId);
            cmd.Parameters.AddWithValue("@user_id", userId);
            var now = DateTime.UtcNow;
            cmd.Parameters.AddWithValue("@now", now);
            cmd.Parameters.AddWithValue("@idle_cutoff", now.AddHours(-24));
            return cmd.ExecuteScalar() != null;
        }

        public override UserRefreshToken? GetById(int id)
        {
            using var connection = _dbConnection.CreateOpenConnection();
            using var cmd = connection.CreateCommand();

            cmd.CommandText = @"SELECT * FROM UserRefreshToken
                                WHERE id = @id";

            cmd.Parameters.AddWithValue("@id", id);

            using var reader = cmd.ExecuteReader();

            if (!reader.Read())
                return null;
            return MapToUserRefreshToken(reader);
        }

        public UserRefreshToken? GetByToken(string refreshTokenHash)
        {
            using var connection = _dbConnection.CreateOpenConnection();
            using var cmd = connection.CreateCommand();

            cmd.CommandText = @"SELECT * FROM UserRefreshToken
                                 WHERE token_hash = @token_hash";

            cmd.Parameters.AddWithValue("@token_hash", refreshTokenHash);

            using var reader = cmd.ExecuteReader();

            if (!reader.Read())
                return null;
            return MapToUserRefreshToken(reader);
        }

        public UserRefreshToken MapToUserRefreshToken(SqliteDataReader reader)
        {
            int revokedAtInd = reader.GetOrdinal("revoked_at");

            DateTime? revokedAt = reader.IsDBNull(revokedAtInd) ? null : reader.GetDateTime(revokedAtInd);

            var userRefreshToken = new UserRefreshToken(
                    reader.GetInt32(reader.GetOrdinal("id")),
                    reader.GetInt32(reader.GetOrdinal("user_id")),
                    reader.GetString(reader.GetOrdinal("token_hash")),
                    reader.GetDateTime(reader.GetOrdinal("created_at")),
                    reader.GetDateTime(reader.GetOrdinal("expires_at")),
                    revokedAt,
                    reader.GetString(reader.GetOrdinal("session_id"))
                );
            return userRefreshToken;
        }
    }
}
