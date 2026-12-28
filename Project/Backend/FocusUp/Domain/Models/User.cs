using System;

namespace FocusUp.Domain.Models;

public class User : BaseModel
{
    public string Username { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;

    public User()
    {
    }

    public User(string username, string email, string passwordHash)
    {
        Username = username;
        Email = email;
        PasswordHash = passwordHash;
    }

    public void UpdateProfile(string username, string email)
    {
        Username = username;
        Email = email;
    }

    public void ChangePassword(string newPasswordHash)
    {
        PasswordHash = newPasswordHash;
    }

    public override bool ValidateData()
    {
        return
            !string.IsNullOrWhiteSpace(Username) &&
            !string.IsNullOrWhiteSpace(Email) &&
            !string.IsNullOrWhiteSpace(PasswordHash);
    }

    public override void UpdateDate()
    {
        UpdatedAt = DateTime.Now;
    }
}
