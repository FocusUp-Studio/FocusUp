using System.ComponentModel.DataAnnotations;
using System;

namespace FocusUp.Application.DTOs
{
    public class ForgotPasswordRequest
    {
        [Required, EmailAddress, StringLength(254)]
        public required string Email { get; set; } = string.Empty;
    }
}
