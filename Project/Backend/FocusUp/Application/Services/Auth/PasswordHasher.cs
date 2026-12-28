using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using IdentityHasher = Microsoft.AspNetCore.Identity.PasswordHasher<object>;

namespace FocusUp.Application.Services.Auth
{
    public class PasswordHasher
    {
        // OWASP Password Storage Cheat Sheet minimum PBKDF2-HMAC-SHA512 work
        // factor as of December 2026: 220,000. Use the framework's IdentityV3
        // format (random salt, embedded algorithm parameters, constant-time
        // verification), not a custom prehash or truncated BCrypt password.
        public const int IterationCount = 220_000;
        private static readonly object Context = new();
        private static readonly IdentityHasher Hasher = new(Options.Create(new PasswordHasherOptions
        {
            CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
            IterationCount = IterationCount
        }));
        private static readonly string DummyHash =
            Hasher.HashPassword(Context, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

        public string PasswordHashing(string password) => Hasher.HashPassword(Context, password);

        public bool PasswordVerify(string password, string hash) => PasswordVerify(password, hash, out _);

        public bool PasswordVerify(string password, string hash, out bool needsUpgrade)
        {
            needsUpgrade = false;
            try
            {
                // Only legacy BCrypt hashes use the old verifier. Rehash after
                // a successful login, never on a failed attempt.
                if (hash.StartsWith("$2a$", StringComparison.Ordinal) ||
                    hash.StartsWith("$2b$", StringComparison.Ordinal) ||
                    hash.StartsWith("$2y$", StringComparison.Ordinal))
                {
                    // Legacy BCrypt cannot distinguish suffixes after 72 UTF-8
                    // bytes. Do not migrate an ambiguous long password; reset it.
                    if (System.Text.Encoding.UTF8.GetByteCount(password) > 72 || password.Contains('\0'))
                    {
                        VerifyUnknownUser(password);
                        return false;
                    }

                    bool valid = BCrypt.Net.BCrypt.Verify(password, hash);
                    needsUpgrade = valid;
                    return valid;
                }

                var result = Hasher.VerifyHashedPassword(Context, hash, password);
                needsUpgrade = result == PasswordVerificationResult.SuccessRehashNeeded;
                return result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
            }
            catch (Exception exception) when (exception is FormatException or ArgumentException or BCrypt.Net.SaltParseException)
            {
                // Corrupt or unknown hash formats never authenticate and do not
                // disclose an internal parser failure to the client.
                VerifyUnknownUser(password);
                return false;
            }
        }

        public void VerifyUnknownUser(string password) =>
            Hasher.VerifyHashedPassword(Context, DummyHash, password);
    }
}
