namespace Laundry.Domain.Security;

/// <summary>One password rule for every account type.</summary>
public static class PasswordPolicy
{
    public const int MinLength = 8;

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password12", "password123", "passw0rd", "passw0rd1", "12345678", "123456789", "1234567890",
        "qwerty123", "qwertyuiop", "iloveyou1", "welcome1", "welcome123", "admin123", "admin1234", "abc12345", "abcd1234",
        "letmein1", "football1", "sunshine1", "princess1", "laundry123", "cleanwash1", "cleanwash123", "nigeria123", "lagos123"
    };

    /// <summary>Null when acceptable; otherwise a message explaining what to change.</summary>
    public static string? Validate(string? password, string? email = null)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinLength)
            return $"Password must be at least {MinLength} characters.";
        if (password.Length > 128)
            return "Password is too long (maximum 128 characters).";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "Password must contain both letters and numbers.";
        if (Common.Contains(password))
            return "That password is too common. Choose something harder to guess.";
        var local = email?.Split('@')[0];
        if (!string.IsNullOrEmpty(local) && local.Length >= 4 && password.Contains(local, StringComparison.OrdinalIgnoreCase))
            return "Password must not contain your email name.";
        return null;
    }
}
