using System;
using System.ComponentModel.DataAnnotations;

namespace WebQuanLyKhachSan.Models
{
    public class JobPosting
    {
        [Key]
        public int JobId { get; set; }

        [Required]
        public string Title { get; set; } = "";

        public string Shift { get; set; } = "Toàn thời gian / Ca xoay";

        public string Salary { get; set; } = "Thỏa thuận";

        public string Requirements { get; set; } = "";

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }

    public class JobApplication
    {
        [Key]
        public int ApplicationId { get; set; }

        public int? JobId { get; set; }

        [Required]
        public string JobTitle { get; set; } = "";

        [Required]
        public string ApplicantName { get; set; } = "";

        [Required]
        public string Phone { get; set; } = "";

        public string? Email { get; set; }

        public string? Note { get; set; }

        public string Status { get; set; } = "Chờ duyệt";

        public DateTime SubmittedAt { get; set; } = DateTime.Now;
    }
}

