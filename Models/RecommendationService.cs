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
            return await _context.Vouchers
                .Where(v => v.IsActive && v.UsageLimit > v.UsedCount)
                .ToListAsync();
        }
    }
}