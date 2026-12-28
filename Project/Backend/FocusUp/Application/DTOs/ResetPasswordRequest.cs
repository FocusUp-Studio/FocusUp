using System.ComponentModel.DataAnnotations;
using System;

namespace FocusUp.Application.DTOs;

public class ResetPasswordRequest
{
    [Required, RegularExpression("^[A-Fa-f0-9]{64}$")]
    public required string Token { get; set; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 12)]
    public required string NewPassword { get; set; } = string.Empty;
}
