using Microsoft.AspNetCore.Mvc;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Models;
using WebQuanLyKhachSan.Services; // Gọi service email
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace WebQuanLyKhachSan.Controllers
{
    public class BookingController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IEmailService _emailService; // Khai báo service

        // Tiêm IEmailService vào
        public BookingController(ApplicationDbContext context, IConfiguration configuration, IEmailService emailService)
        {
            _context = context;
            _configuration = configuration;
            _emailService = emailService;
        }

        public IActionResult BookNow(int id, string? extraRoomIds = null)
        {
            var room = _context.Rooms.Find(id);
            if (room == null) return NotFound();
            
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return RedirectToAction("Login", "User");

            // Lấy danh sách các phòng trống khác để hỗ trợ chức năng Đặt nhiều phòng cùng lúc
            var otherAvailableRooms = _context.Rooms
                .Where(r => r.RoomId != id && r.Status == "Trống")
                .OrderBy(r => r.RoomNumber)
                .ToList();
            ViewBag.OtherAvailableRooms = otherAvailableRooms;

            var selectedIds = new List<int>();
            if (!string.IsNullOrWhiteSpace(extraRoomIds))
            {
                foreach (var part in extraRoomIds.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(part.Trim(), out int parsedId) && parsedId != id)
                    {
                        selectedIds.Add(parsedId);
                    }
                }
            }
            ViewBag.SelectedExtraRoomIds = selectedIds;
            
            return View(room);
        }

        // ==========================================
        // 1. API XỬ LÝ MÃ GIẢM GIÁ (VOUCHER) BẰNG AJAX
        // ==========================================
        [HttpPost]
        public async Task<IActionResult> ApplyVoucher([FromQuery] string code, [FromQuery] decimal totalAmount)
        {
            if (string.IsNullOrEmpty(code))
                return Json(new { success = false, message = "Vui lòng nhập mã giảm giá." });

            // Tìm mã voucher trong DB, bỏ qua phân biệt hoa/thường
            var voucher = await _context.Vouchers
                .FirstOrDefaultAsync(v => v.Code.ToUpper() == code.ToUpper() && v.IsActive);

            if (voucher == null)
                return Json(new { success = false, message = "Mã giảm giá không tồn tại hoặc đã bị khóa." });

            if (voucher.ExpiryDate < DateTime.Now)
                return Json(new { success = false, message = "Mã giảm giá đã hết hạn." });

            if (voucher.UsedCount >= voucher.UsageLimit)
                return Json(new { success = false, message = "Mã giảm giá đã hết lượt sử dụng." });

            // [BẢO MẬT VOUCHER THEO HẠNG KHÁCH HÀNG]: Mã VIP hoặc giảm sâu (>25%) chỉ dành cho khách đã từng đặt phòng
            string codeUpper = voucher.Code.ToUpperInvariant();
            if (codeUpper.Contains("VIP") || codeUpper.Contains("TRIAN") || voucher.DiscountPercent > 25)
            {
                var username = HttpContext.Session.GetString("Username");
                var currentUser = !string.IsNullOrEmpty(username)
                    ? await _context.Users.FirstOrDefaultAsync(u => u.Username == username)
                    : null;

                int prevBookings = currentUser != null
                    ? await _context.Bookings.CountAsync(b => b.UserId == currentUser.UserId && b.BookingStatus != "Đã hủy" && b.BookingStatus != "Chờ hủy")
                    : 0;

                if (currentUser == null || (currentUser.Role != "Admin" && prevBookings < 1))
                {
                    return Json(new { success = false, message = "Mã giảm giá đặc biệt này chỉ áp dụng cho Khách hàng Thân thiết đã từng lưu trú tại khách sạn!" });
                }
            }

            // Tính toán số tiền được giảm
            decimal discountAmount = totalAmount * (voucher.DiscountPercent / 100m);
            if (discountAmount > voucher.MaxDiscountAmount)
            {
                discountAmount = voucher.MaxDiscountAmount;
            }

            return Json(new { 
                success = true, 
                message = $"Áp dụng mã thành công! Bạn được giảm {discountAmount:N0} ₫", 
                discountAmount = discountAmount 
            });
        }

        public IActionResult ChangeRoom(int id)
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return RedirectToAction("Login", "User");

            var user = _context.Users.FirstOrDefault(u => u.Username == username);
            var booking = _context.Bookings.Find(id);
            if (user == null || booking == null) return NotFound();

            // [BẢO MẬT - CHỐNG IDOR]: Chỉ chủ đơn (hoặc Admin) mới được phép đổi phòng của đơn này
            var role = HttpContext.Session.GetString("Role");
            if (booking.UserId != user.UserId && role != "Admin")
            {
                return Forbid();
            }

            HttpContext.Session.SetInt32("ChangingBookingId", id);
            return RedirectToAction("Index", "Home");
        }

        public IActionResult CancelBooking(int id)
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return RedirectToAction("Login", "User");

            var user = _context.Users.FirstOrDefault(u => u.Username == username);
            var booking = _context.Bookings.Include(b => b.Room).FirstOrDefault(b => b.BookingId == id);
            if (user == null || booking == null) return RedirectToAction("MyHistory");

            // [BẢO MẬT - CHỐNG IDOR]: Chỉ chủ đơn (hoặc Admin) mới được hủy đơn
            var role = HttpContext.Session.GetString("Role");
            if (booking.UserId != user.UserId && role != "Admin")
            {
                return Forbid();
            }

            booking.BookingStatus = "Đã hủy";
            if (booking.Room != null && booking.Room.Status == "Đã đặt")
            {
                booking.Room.Status = "Trống";
            }
            
            _context.Update(booking);
            _context.SaveChanges();
            return RedirectToAction("MyHistory");
        }

        // ==========================================
        // 2. XÁC NHẬN ĐẶT PHÒNG (LƯU VOUCHER, ĐẶT CỌC & ĐẶT NHIỀU PHÒNG)
        // ==========================================
        [HttpPost]
        public async Task<IActionResult> ConfirmBooking(
            int roomId,
            string paymentMethod,
            DateTime checkIn,
            DateTime checkOut,
            string fullName,
            string phone,
            string email,
            string note,
            decimal totalAmount,
            string appliedVoucherCode,
            decimal depositAmount = 0,
            string paymentOption = "Full",
            List<int>? extraRoomIds = null,
            List<string>? selectedServices = null)
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return RedirectToAction("Login", "User");

            var user = _context.Users.FirstOrDefault(u => u.Username == username);
            var room = _context.Rooms.Find(roomId);
            if (user == null || room == null) return NotFound();

            // Danh sách toàn bộ phòng được đặt trong lần này (phòng chính + các phòng đặt gộp nếu có)
            var allSelectedRooms = new List<Room> { room };
            if (extraRoomIds != null && extraRoomIds.Any())
            {
                var extraRooms = _context.Rooms
                    .Where(r => extraRoomIds.Contains(r.RoomId) && r.RoomId != roomId && r.Status == "Trống")
                    .ToList();
                allSelectedRooms.AddRange(extraRooms);
            }

            decimal combinedBasePrice = allSelectedRooms.Sum(r => r.Price);

            // [BẢO MẬT]: Tính phí dịch vụ đi kèm trên Server theo bảng giá cố định
            var servicePriceCatalog = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
            {
                { "Khăn tắm", 20000m },
                { "Nước ngọt", 30000m },
                { "Kem đánh răng", 15000m },
                { "Ăn sáng", 100000m }
            };
            decimal extraServicePrice = 0;
            if (selectedServices != null && selectedServices.Any())
            {
                foreach (var svc in selectedServices.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (servicePriceCatalog.TryGetValue(svc.Trim(), out decimal svcPrice))
                    {
                        extraServicePrice += svcPrice;
                    }
                }
            }

            // Xử lý trừ lượt sử dụng của Voucher nếu có
            decimal discountValue = 0;
            if (!string.IsNullOrEmpty(appliedVoucherCode))
            {
                var voucher = await _context.Vouchers.FirstOrDefaultAsync(v => v.Code.ToUpper() == appliedVoucherCode.ToUpper() && v.IsActive);
                if (voucher != null && voucher.ExpiryDate >= DateTime.Now && voucher.UsedCount < voucher.UsageLimit)
                {
                    // Tăng số lượt đã sử dụng lên 1
                    voucher.UsedCount += 1;
                    _context.Update(voucher);

                    // Tính lại số tiền đã giảm (để lưu vào log/DB)
                    discountValue = combinedBasePrice * (voucher.DiscountPercent / 100m);
                    if (discountValue > voucher.MaxDiscountAmount) discountValue = voucher.MaxDiscountAmount;
                }
                else
                {
                    appliedVoucherCode = null; // Hủy mã nếu không hợp lệ lúc submit
                }
            }

            // [BẢO MẬT]: Tự tính lại tổng tiền & tiền cọc 30% trên Server, KHÔNG tin số tiền từ trình duyệt gửi lên
            totalAmount = Math.Max(0, (combinedBasePrice + extraServicePrice) - discountValue);

            bool isDeposit = string.Equals(paymentOption, "Deposit", StringComparison.OrdinalIgnoreCase);
            decimal finalDepositAmount = isDeposit
                ? Math.Round(totalAmount * 0.3m, 0)
                : totalAmount;

            var changingId = HttpContext.Session.GetInt32("ChangingBookingId");
            var createdBookingIds = new List<int>();

            if (changingId != null)
            {
                var oldBooking = _context.Bookings.Find(changingId);
                if (oldBooking != null && oldBooking.UserId == user.UserId)
                {
                    oldBooking.RoomId = roomId;
                    oldBooking.BookingStatus = (paymentMethod == "VNPay")
                        ? "Chờ thanh toán"
                        : (isDeposit ? "Chờ xác nhận (Cọc 30%)" : "Chờ xác nhận");
                    oldBooking.CreatedAt = DateTime.Now;
                    oldBooking.CheckIn = checkIn;
                    oldBooking.CheckOut = checkOut;
                    oldBooking.FullName = fullName;
                    oldBooking.Phone = phone;
                    oldBooking.Email = email;
                    oldBooking.Note = note;
                    
                    // Cập nhật giá trị voucher, tiền cọc và tổng tiền
                    oldBooking.TotalPrice = totalAmount;
                    oldBooking.DepositAmount = finalDepositAmount;
                    oldBooking.VoucherCode = appliedVoucherCode;
                    oldBooking.DiscountAmount = discountValue;

                    _context.Update(oldBooking);
                    _context.SaveChanges();
                    createdBookingIds.Add(oldBooking.BookingId);
                }
                HttpContext.Session.Remove("ChangingBookingId");
            }
            else
            {
                int roomCount = allSelectedRooms.Count;
                string multiRoomNote = roomCount > 1
                    ? $"[Đặt gộp {roomCount} phòng: {string.Join(", ", allSelectedRooms.Select(r => r.RoomNumber))}] {note}".Trim()
                    : note;

                for (int i = 0; i < allSelectedRooms.Count; i++)
                {
                    var selectedRoom = allSelectedRooms[i];
                    // Phân bổ tỷ lệ tiền cho từng phòng trong đơn đặt nhiều phòng
                    decimal ratio = combinedBasePrice > 0 ? (selectedRoom.Price / combinedBasePrice) : (1m / roomCount);
                    decimal roomTotal = roomCount == 1 ? totalAmount : Math.Round(totalAmount * ratio, 0);
                    decimal roomDeposit = roomCount == 1 ? finalDepositAmount : Math.Round(finalDepositAmount * ratio, 0);
                    decimal roomDiscount = roomCount == 1 ? discountValue : Math.Round(discountValue * ratio, 0);

                    var booking = new Booking
                    {
                        RoomId = selectedRoom.RoomId,
                        UserId = user.UserId,
                        BookingStatus = (paymentMethod == "VNPay")
                            ? "Chờ thanh toán"
                            : (isDeposit ? "Chờ xác nhận (Cọc 30%)" : "Chờ xác nhận"),
                        CreatedAt = DateTime.Now,
                        CheckIn = checkIn,
                        CheckOut = checkOut,
                        FullName = fullName,
                        Phone = phone,
                        Email = email,
                        Note = multiRoomNote,
                        TotalPrice = roomTotal,
                        DepositAmount = roomDeposit,
                        VoucherCode = appliedVoucherCode,
                        DiscountAmount = roomDiscount
                    };
                    _context.Bookings.Add(booking);
                    _context.SaveChanges();
                    createdBookingIds.Add(booking.BookingId);
                }
            }

            // Xử lý VNPay với số tiền cần thanh toán ngay (Toàn bộ hoặc Cọc 30%)
            if (paymentMethod == "VNPay" && createdBookingIds.Any())
            {
                string reqScheme = Request.Headers["X-Forwarded-Proto"].FirstOrDefault() ?? Request.Scheme;
                string vnp_Returnurl = Request.Host.HasValue
                    ? $"{reqScheme}://{Request.Host}/Booking/VnPayReturn"
                    : (_configuration["VnPayConfig:ReturnUrl"] ?? "http://localhost:5194/Booking/VnPayReturn");
                string vnp_Url = _configuration["VnPayConfig:BaseUrl"];
                string vnp_TmnCode = _configuration["VnPayConfig:TmnCode"];
                string vnp_HashSecret = _configuration["VnPayConfig:HashSecret"];

                decimal amountToPayNow = isDeposit ? finalDepositAmount : totalAmount;
                string joinedBookingIds = string.Join("-", createdBookingIds);
                string joinedRoomNumbers = string.Join(",", allSelectedRooms.Select(r => r.RoomNumber));

                VnPayLibrary vnpay = new VnPayLibrary();
                vnpay.AddRequestData("vnp_Version", _configuration["VnPayConfig:Version"]);
                vnpay.AddRequestData("vnp_Command", _configuration["VnPayConfig:Command"]);
                vnpay.AddRequestData("vnp_TmnCode", vnp_TmnCode);
                
                // Đẩy số tiền thanh toán (100% hoặc cọc 30%) lên VNPay
                vnpay.AddRequestData("vnp_Amount", ((long)Math.Round(amountToPayNow * 100)).ToString());
                
                vnpay.AddRequestData("vnp_CreateDate", DateTime.Now.ToString("yyyyMMddHHmmss"));
                vnpay.AddRequestData("vnp_CurrCode", _configuration["VnPayConfig:CurrCode"]);
                vnpay.AddRequestData("vnp_IpAddr", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
                vnpay.AddRequestData("vnp_Locale", _configuration["VnPayConfig:Locale"]);
                vnpay.AddRequestData("vnp_OrderInfo", $"Thanh toan {(isDeposit ? "coc 30% " : "")}phong {joinedRoomNumbers} don {joinedBookingIds}");
                vnpay.AddRequestData("vnp_OrderType", "other"); 
                vnpay.AddRequestData("vnp_ReturnUrl", vnp_Returnurl);
                vnpay.AddRequestData("vnp_TxnRef", joinedBookingIds + "_" + DateTime.Now.Ticks.ToString()); 

                string paymentUrl = vnpay.CreateRequestUrl(vnp_Url, vnp_HashSecret);
                return Redirect(paymentUrl);
            }

            TempData["Message"] = allSelectedRooms.Count > 1
                ? $"Đã tạo thành công {allSelectedRooms.Count} đơn đặt phòng ({string.Join(", ", allSelectedRooms.Select(r => "Phòng " + r.RoomNumber))})!"
                : "Đặt phòng thành công!";

            return RedirectToAction("MyHistory");
        }

        // ==========================================
        // 3. XỬ LÝ KẾT QUẢ VNPAY TRẢ VỀ (CẬP NHẬT EMAIL + CỌC + NHIỀU PHÒNG)
        // ==========================================
        public async Task<IActionResult> VnPayReturn()
        {
            var vnp_HashSecret = _configuration["VnPayConfig:HashSecret"];
            var vnpayData = Request.Query;
            
            VnPayLibrary vnpay = new VnPayLibrary();
            foreach (var (key, value) in vnpayData)
            {
                if (!string.IsNullOrEmpty(key) && key.StartsWith("vnp_"))
                {
                    vnpay.AddResponseData(key, value);
                }
            }

            string vnp_ResponseCode = vnpay.GetResponseData("vnp_ResponseCode");
            string vnp_TransactionStatus = vnpay.GetResponseData("vnp_TransactionStatus");
            string vnp_SecureHash = Request.Query["vnp_SecureHash"];
            
            bool checkSignature = vnpay.ValidateSignature(vnp_SecureHash, vnp_HashSecret);
            
            if (checkSignature)
            {
                if (vnp_ResponseCode == "00" && vnp_TransactionStatus == "00")
                {
                    string txnRef = vnpay.GetResponseData("vnp_TxnRef");
                    string idsPart = txnRef.Split('_')[0];
                    var bookingIds = idsPart.Split('-', StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => int.TryParse(s, out int id) ? id : 0)
                        .Where(id => id > 0)
                        .ToList();

                    var bookings = _context.Bookings
                        .Include(b => b.Room)
                        .Where(b => bookingIds.Contains(b.BookingId))
                        .ToList();
                    
                    if (bookings.Any())
                    {
                        foreach (var booking in bookings)
                        {
                            bool isDepositBooking = booking.DepositAmount > 0 && booking.DepositAmount < booking.TotalPrice;
                            booking.BookingStatus = isDepositBooking ? "Đã đặt cọc (30%)" : "Đã xác nhận";
                            if (booking.Room != null) booking.Room.Status = "Đã đặt";
                            _context.Update(booking);
                        }
                        _context.SaveChanges();

                        var firstBooking = bookings.First();
                        // Gọi Service gửi mail
                        if (!string.IsNullOrEmpty(firstBooking.Email))
                        {
                            string subject = "Xác nhận đặt phòng thành công - Hotel Vienie";
                            decimal totalOrderPrice = bookings.Sum(b => b.TotalPrice > 0 ? b.TotalPrice : (b.Room?.Price ?? 0));
                            decimal totalPaidNow = bookings.Sum(b => b.DepositAmount > 0 ? b.DepositAmount : (b.TotalPrice > 0 ? b.TotalPrice : (b.Room?.Price ?? 0)));
                            decimal remainingBalance = Math.Max(0, totalOrderPrice - totalPaidNow);
                            string roomNames = string.Join(", ", bookings.Select(b => b.Room?.RoomNumber ?? ""));

                            string htmlMessage = $@"
                                <div style='font-family: Arial, sans-serif; border: 1px solid #ddd; padding: 20px; border-radius: 10px; max-width: 600px;'>
                                    <h2 style='color: #0d6efd; text-align: center;'>CẢM ƠN BẠN ĐÃ ĐẶT PHÒNG!</h2>
                                    <p>Chào <strong>{firstBooking.FullName}</strong>,</p>
                                    <p>Đơn đặt phòng của bạn tại <strong>Hotel Vienie</strong> đã được thanh toán thành công qua VNPAY.</p>
                                    <hr style='border-top: 1px dashed #ccc;'/>
                                    <h3 style='color: #333;'>Chi tiết hóa đơn:</h3>
                                    <ul style='line-height: 1.8; font-size: 16px;'>
                                        <li>Phòng đã đặt ({bookings.Count} phòng): <strong style='color: #0dcaf0;'>{roomNames}</strong></li>
                                        <li>Ngày nhận phòng: <strong>{firstBooking.CheckIn?.ToString("dd/MM/yyyy")}</strong></li>
                                        <li>Ngày trả phòng: <strong>{firstBooking.CheckOut?.ToString("dd/MM/yyyy")}</strong></li>
                                        <li>Mã khuyến mãi đã dùng: <strong>{(string.IsNullOrEmpty(firstBooking.VoucherCode) ? "Không có" : firstBooking.VoucherCode)}</strong></li>
                                        <li>Tổng giá trị đơn: <strong>{totalOrderPrice.ToString("N0")} VNĐ</strong></li>
                                        <li>Đã thanh toán qua VNPAY: <strong style='color: green;'>{totalPaidNow.ToString("N0")} VNĐ</strong></li>
                                        {(remainingBalance > 0 ? $"<li>Còn lại thanh toán khi nhận phòng: <strong style='color: red;'>{remainingBalance.ToString("N0")} VNĐ</strong></li>" : "")}
                                    </ul>
                                    <hr style='border-top: 1px dashed #ccc;'/>
                                    <p>Quý khách vui lòng xuất trình CMND/CCCD hoặc Email này tại quầy Lễ tân khi nhận phòng.</p>
                                    <p>Hẹn gặp lại bạn tại khách sạn!</p>
                                    <p><em>Trân trọng,<br/>Ban quản lý Hotel Vienie</em></p>
                                </div>";

                            await _emailService.SendEmailAsync(firstBooking.Email, subject, htmlMessage);
                        }
                    }
                    TempData["Message"] = "Thanh toán VNPAY thành công! Vui lòng kiểm tra Email.";
                }
                else
                {
                    TempData["Error"] = "Thanh toán thất bại hoặc đã bị hủy.";
                }
            }
            else
            {
                TempData["Error"] = "Lỗi xác thực chữ ký VNPAY.";
            }

            return RedirectToAction("MyHistory");
        }

        public IActionResult MyHistory()
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return RedirectToAction("Login", "User");

            var user = _context.Users.FirstOrDefault(u => u.Username == username);
            if (user == null) return RedirectToAction("Login", "User");

            var history = _context.Bookings
                .Include(b => b.Room)
                .Where(b => b.UserId == user.UserId)
                .OrderByDescending(b => b.CreatedAt)
                .ToList();

            return View(history);
        }
    }
}
