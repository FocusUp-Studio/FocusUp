using System.ComponentModel.DataAnnotations;
using System;

namespace FocusUp.Application.DTOs
{
    public class UpdateTaskRequest
    {
        [Required, StringLength(255)]
        public string Title { get; set; } = string.Empty;
        [StringLength(4000)]
        public string Description { get; set; } = string.Empty;
        [Required, StringLength(20)]
        public string Difficulty { get; set; } = string.Empty;
        [Range(0, 10080)]
        public int DurationMin { get; set; } = 0;
        public int? CategoryId { get; set; } = null ;
        public DateTime? DueDate { get; set; } = null;
        [Required, StringLength(20)]
        public string Status { get; set; } = string.Empty;
    }
}