using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WebQuanLyKhachSan.Models
{
    public class Review
    {
        [Key]
        public int ReviewId { get; set; }

        public int? UserId { get; set; }
        [ForeignKey("UserId")]
        public User? User { get; set; }

        public int? BookingId { get; set; }

        [Required]
        public string CustomerName { get; set; } = "Khách hàng";

        public string RoomType { get; set; } = "Standard";

        [Range(1, 5)]
        public int Rating { get; set; } = 5;

        [Required]
        public string Comment { get; set; } = "";

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}

