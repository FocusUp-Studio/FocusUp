using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace FocusUp.Application.Services.Auth
{
    /// <summary>
    /// Process-local, bounded, keyed identifier throttles complement IP limits
    /// without retaining email addresses, usernames or an unbounded attacker-
    /// controlled dictionary. Occasional hash collisions share a bucket.
    /// </summary>
    public sealed class AuthRequestThrottle
    {
        private const int BucketCount = 16_384;
        private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
        private readonly Bucket[] _login = CreateBuckets();
        private readonly Bucket[] _register = CreateBuckets();
        private readonly Bucket[] _forgot = CreateBuckets();
        private readonly TimeProvider _timeProvider;

        public AuthRequestThrottle(TimeProvider? timeProvider = null) =>
            _timeProvider = timeProvider ?? TimeProvider.System;

        public bool TryBeginLogin(string identifier, out Action success)
        {
            success = () => { };
            if (!Reserve(_login, identifier, 5, TimeSpan.FromMinutes(1), out var bucket, out long start))
                return false;

            // A successful login releases its own reservation. Failed or
            // concurrent in-flight attempts count until the fixed window ends.
            success = () =>
            {
                lock (bucket)
                {
                    if (bucket.WindowStart == start && bucket.Count > 0)
                        bucket.Count--;
                }
            };
            return true;
        }

        public bool TryRegister(string email) =>
            Reserve(_register, email, 5, TimeSpan.FromMinutes(10), out _, out _);

        public bool TryForgotPassword(string email) =>
            Reserve(_forgot, email, 3, TimeSpan.FromMinutes(15), out _, out _);

        private bool Reserve(Bucket[] buckets, string identifier, int limit, TimeSpan window, out Bucket bucket, out long start)
        {
            byte[] normalized = Encoding.UTF8.GetBytes(identifier.Trim().ToUpperInvariant());
            byte[] digest = HMACSHA256.HashData(_key, normalized);
            int index = (int)(BinaryPrimitives.ReadUInt32LittleEndian(digest) % BucketCount);
            bucket = buckets[index];
            lock (bucket)
            {
                long now = _timeProvider.GetTimestamp();
                if (!bucket.Started || _timeProvider.GetElapsedTime(bucket.WindowStart, now) >= window)
                {
                    bucket.Started = true;
                    bucket.WindowStart = now;
                    bucket.Count = 0;
                }
                start = bucket.WindowStart;
                if (bucket.Count >= limit)
                    return false;
                bucket.Count++;
                return true;
            }
        }

        private static Bucket[] CreateBuckets() => Enumerable.Range(0, BucketCount).Select(_ => new Bucket()).ToArray();

        private sealed class Bucket
        {
            public bool Started;
            public long WindowStart;
            public int Count;
        }
    }
}
