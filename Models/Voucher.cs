using System;
using System.ComponentModel.DataAnnotations;

namespace WebQuanLyKhachSan.Models
{
    public class Voucher
    {
        [Key]
        public int VoucherId { get; set; }

        [Required]
        [Display(Name = "Mã giảm giá")]
        public string Code { get; set; } = string.Empty;

        [Display(Name = "Phần trăm giảm (%)")]
        public decimal DiscountPercent { get; set; }

        [Display(Name = "Số tiền giảm tối đa")]
        public decimal MaxDiscountAmount { get; set; }

        [Display(Name = "Hạn sử dụng")]
        public DateTime ExpiryDate { get; set; }

        [Display(Name = "Số lượng mã")]
        public int UsageLimit { get; set; }

        [Display(Name = "Đã dùng")]
        public int UsedCount { get; set; } = 0;

        [Display(Name = "Trạng thái kích hoạt")]
        public bool IsActive { get; set; } = true;
    }
}