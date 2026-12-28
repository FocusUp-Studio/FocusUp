using System.ComponentModel.DataAnnotations;
using System;

namespace FocusUp.Application.DTOs
{
    public class LoginRequest
    {
        [Required, StringLength(254)]
        public string UsernameOrEmail {  get; set; } = string.Empty;
        [Required, StringLength(1024)]
        public string Password { get; set; } = string.Empty;
    }
}