using System.ComponentModel.DataAnnotations;
using System;

namespace FocusUp.Application.DTOs
{
    public class RegisterRequest
    {
        [Required, StringLength(50)]
        public string Username { get; set; } = string.Empty;
        [Required, EmailAddress, StringLength(254)]
        public string Email { get; set; } = string.Empty;
        [Required, StringLength(128, MinimumLength = 12)]
        public string Password { get; set; } = string.Empty;
    }
}
