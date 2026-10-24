namespace WebQuanLyKhachSan.Services
{
    public static class BookingPricing
    {
        public static decimal Calculate(decimal pricePerNight, int nights)
        {
            return pricePerNight * (nights > 0 ? nights : 1);
        }
    }
}