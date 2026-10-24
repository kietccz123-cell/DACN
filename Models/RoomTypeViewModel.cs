using System;
using System.Collections.Generic;

namespace WebQuanLyKhachSan.Models
{
    public class RoomTypeViewModel
    {
        public int FirstRoomId { get; set; }
        public string? RoomType { get; set; }
        public decimal Price { get; set; }
        public string? ImagePath { get; set; }
        public int AvailableCount { get; set; }
        
        // DÒNG NÀY QUAN TRỌNG NHẤT - ĐỂ HẾT LỖI CS0117
        public List<Room>? AllRoomsInType { get; set; } 

        // ==========================================
        // CÁC BIẾN HIỂN THỊ RA GIAO DIỆN CHO AI
        // ==========================================
        public decimal FinalPrice { get; set; }
        public int PriceChangePercent { get; set; }
        public string PriceChangeText => PriceChangePercent > 0 ? $"+{PriceChangePercent}%" : (PriceChangePercent < 0 ? $"{PriceChangePercent}%" : "");
        public string AiLabel { get; set; } = "";
        public string BadgeClass { get; set; } = "";
        public string IconClass { get; set; } = "";
        public bool IsPriceChanged => FinalPrice != Price;

        // ==========================================
        // THUẬT TOÁN AI: TÍNH GIÁ ĐỘNG (DYNAMIC PRICING)
        // ==========================================
        public void CalculateDynamicPrice(int totalAssumedRooms = 10)
        {
            if (AvailableCount <= 0)
            {
                FinalPrice = Price;
                PriceChangePercent = 0;
                AiLabel = "";
                return;
            }

            // 1. Phân tích tỷ lệ lấp đầy và thời gian thực
            double occupancyRate = (totalAssumedRooms - AvailableCount) / (double)totalAssumedRooms;
            bool isWeekend = (DateTime.Now.DayOfWeek == DayOfWeek.Saturday || DateTime.Now.DayOfWeek == DayOfWeek.Sunday);
            bool isTopBooked = RoomType != null && RoomType.Contains("Deluxe");

            double multiplier = 1.0;

            // 2. Chạy luật AI đánh giá nhu cầu
            if (occupancyRate >= 0.8 || AvailableCount == 1) {
                // Sắp hết phòng (chỉ còn 1 phòng hoặc lấp đầy >= 80%) -> Cầu cao -> Tăng 10%
                multiplier = 1.10;
                PriceChangePercent = 10;
                AiLabel = "Nhu cầu cao (+10%)";
                BadgeClass = "bg-danger text-white";
                IconClass = "bi-graph-up-arrow";
            }
            else if (isTopBooked) {
                // Hạng phòng đang bán chạy -> Tăng nhẹ 5%
                multiplier = 1.05;
                PriceChangePercent = 5;
                AiLabel = "Nhu cầu cao (+5%)";
                BadgeClass = "bg-warning text-dark";
                IconClass = "bi-fire";
            }
            else {
                // Phòng còn nhiều trống -> Cầu thấp -> Giảm giá kích cầu
                if (isWeekend) {
                    multiplier = 0.95; // Cuối tuần giảm 5%
                    PriceChangePercent = -5;
                    AiLabel = "Ưu đãi (-5%)";
                } else {
                    multiplier = 0.85; // Ngày thường giảm 15%
                    PriceChangePercent = -15;
                    AiLabel = "Ưu đãi (-15%)";
                }
                BadgeClass = "bg-success text-white";
                IconClass = "bi-tag-fill";
            }

            // 3. Chốt chặn an toàn (Capping) không cho tăng/giảm quá lố
            if (multiplier > 1.10) multiplier = 1.10;
            if (multiplier < 0.85) multiplier = 0.85;

            // 4. Cập nhật giá cuối cùng
            FinalPrice = Math.Round(Price * (decimal)multiplier, 0);
        }
    }
}
