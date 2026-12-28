using System.ComponentModel.DataAnnotations;
using System;

namespace FocusUp.Application.DTOs
{
    public class CategoryRequest
    {
        [Required, StringLength(50)]
        public string Name { get; set; } = string.Empty;
        [Required, RegularExpression("^#[A-Fa-f0-9]{6}$")]
        public string Color { get; set; } = string.Empty;
    }
}
