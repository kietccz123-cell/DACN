using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Models;

namespace WebQuanLyKhachSan.Services
{
    public class RecommendationService
    {
        private readonly ApplicationDbContext _context;
        public RecommendationService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<RoomRecommendation>> RecommendAsync(int? userId, DateTime? checkIn, DateTime? checkOut, decimal? budget, int top)
        {
            var rooms = await _context.Rooms
                .Where(r => r.Status == "Available" || r.Status == "Trống" || r.Status == "Còn trống")
                .Take(top)
                .ToListAsync();

            return rooms.Select(r => new RoomRecommendation
            {
                Room = r,
                Score = 85,
                Reasons = new List<string> { "Phòng phù hợp với bạn" }
            }).ToList();
        }

        public async Task<List<Voucher>> SuggestVouchersAsync(int userId)
        {
            var now = DateTime.Now;
            var allActive = await _context.Vouchers
                .Where(v => v.IsActive && v.UsageLimit > v.UsedCount && v.ExpiryDate >= now)
                .ToListAsync();

            var user = await _context.Users.FirstOrDefaultAsync(u => u.UserId == userId);
            if (user == null)
            {
                return new List<Voucher>();
            }

            // Đếm số đơn đặt phòng hợp lệ của khách hàng này
            int validBookingsCount = await _context.Bookings
                .CountAsync(b => b.UserId == userId && b.BookingStatus != "Đã hủy" && b.BookingStatus != "Chờ hủy");

            bool isVipOrLoyal = user.Role == "Admin" || validBookingsCount >= 1;

            return allActive.Where(v =>
            {
                string codeUpper = (v.Code ?? "").ToUpperInvariant();
                // Mã nội bộ / riêng tư tuyệt đối không bao giờ tự động khai trên Chatbot
                if (codeUpper.StartsWith("SECRET") || codeUpper.StartsWith("PRIVATE") || codeUpper.StartsWith("INTERNAL"))
                    return false;

                // Mã VIP hoặc mã giảm sâu (> 25%) chỉ hiển thị cho Khách thân thiết (đã từng đặt phòng) hoặc Admin
                bool isVipVoucher = codeUpper.Contains("VIP") || codeUpper.Contains("TRIAN") || v.DiscountPercent > 25;
                if (isVipVoucher && !isVipOrLoyal)
                    return false;

                return true;
            }).ToList();
        }
    }
}
