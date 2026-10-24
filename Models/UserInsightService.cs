using Microsoft.EntityFrameworkCore;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Models;

namespace WebQuanLyKhachSan.Services
{
    public class UserInsightService
    {
        private readonly ApplicationDbContext _context;
        public UserInsightService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<UserProfile> GetProfileAsync(int userId)
        {
            // Khung code cơ bản để Chatbot chạy trước. Khi chạy lên được ta sẽ ráp logic tính toán phức tạp vào sau.
            return new UserProfile
            {
                Segment = "Thân thiết",
                ValidStays = 3,
                TotalSpent = 1500000,
                FavoriteRoomType = "Deluxe"
            };
        }
    }
}