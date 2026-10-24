using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WebQuanLyKhachSan.Models
{
    public class Room
    {
        [Key]
        public int RoomId { get; set; }

        [Required]
        public string RoomNumber { get; set; } = string.Empty;

        [Required]
        public string RoomType { get; set; } = string.Empty;

        [Required]
        [Column(TypeName = "decimal(18,2)")] // Thêm dòng này để hết cảnh báo Price
        public decimal Price { get; set; }

        public string Status { get; set; } = "Trống";
        public string? ImagePath { get; set; }
    }
}