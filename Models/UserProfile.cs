namespace WebQuanLyKhachSan.Models
{
    public class UserProfile
    {
        public int ValidStays { get; set; }
        public decimal TotalSpent { get; set; }
        public decimal AvgNightlyPrice { get; set; }
        public string? FavoriteRoomType { get; set; }
        public string Segment { get; set; } = "Mới";
    }
}