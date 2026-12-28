using System.Text.RegularExpressions;

namespace FocusUp.Tests.Http;

internal static partial class PasswordResetMailPattern
{
    [GeneratedRegex(@"[#]token=([A-Fa-f0-9]+)")]
    internal static partial Regex Token();
}
