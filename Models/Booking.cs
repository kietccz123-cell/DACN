using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WebQuanLyKhachSan.Models
{
    public class Booking
    {
        [Key]
        public int BookingId { get; set; }

        // --- GIỮ NGUYÊN GỐC ---
        public int UserId { get; set; }
        [ForeignKey("UserId")]
        public User? User { get; set; }

        public int RoomId { get; set; }
        [ForeignKey("RoomId")]
        public Room? Room { get; set; }

        [Required]
        public DateTime CheckInDate { get; set; }
        
        [Required]
        public DateTime CheckOutDate { get; set; }
        
        public string? BookingStatus { get; set; } 

        [NotMapped]
        public string? Status 
        { 
            get => BookingStatus; 
            set => BookingStatus = value; 
        } 

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        // --- CẬP NHẬT THÊM DẤU ? ĐỂ KHÔNG BỊ LỖI NULL ---
        public DateTime? CheckIn { get; set; }  // Thêm dấu ?
        public DateTime? CheckOut { get; set; } // Thêm dấu ?
        public string? FullName { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Note { get; set; }

        // --- BỔ SUNG THÔNG TIN VOUCHER VÀ GIÁ TIỀN ---
        public string? VoucherCode { get; set; }       // Lưu mã giảm giá khách đã dùng
        public decimal DiscountAmount { get; set; }    // Số tiền được giảm
        public decimal TotalPrice { get; set; }        // Tổng tiền sau khi trừ giảm giá
        public decimal DepositAmount { get; set; }
    }
}