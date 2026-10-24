namespace WebQuanLyKhachSan.Models
{
    public class RoomRecommendation
    {
        public Room Room { get; set; } = null!;
        public double Score { get; set; }
        public List<string> Reasons { get; set; } = new List<string>();
    }
}