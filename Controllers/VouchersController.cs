using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebQuanLyKhachSan.Models;
using WebQuanLyKhachSan.Data; // <-- Thêm dòng này để nhận diện ApplicationDbContext
using System;
using System.Threading.Tasks;
using WebQuanLyKhachSan.Filters;

namespace WebQuanLyKhachSan.Controllers
{
    [AdminOnly] // Bảo mật: chỉ Admin được quản lý mã giảm giá
    public class VouchersController : Controller
    {
        private readonly ApplicationDbContext _context;

        public VouchersController(ApplicationDbContext context)
        {
            _context = context;
        }

        // 1. Xem danh sách Voucher
        public async Task<IActionResult> Index()
        {
            var vouchers = await _context.Vouchers.ToListAsync();
            return View(vouchers);
        }

        // 2. Giao diện thêm Voucher mới
        public IActionResult Create()
        {
            return View();
        }

        // 3. Xử lý lưu Voucher mới vào Database
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Voucher voucher)
        {
            if (ModelState.IsValid)
            {
                // Viết hoa mã voucher để đồng bộ khi khách nhập
                voucher.Code = voucher.Code.ToUpper().Trim();
                _context.Vouchers.Add(voucher);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Tạo mã giảm giá thành công!";
                return RedirectToAction(nameof(Index));
            }
            return View(voucher);
        }

        // 4. Xóa Voucher
        public async Task<IActionResult> Delete(int id)
        {
            var voucher = await _context.Vouchers.FindAsync(id);
            if (voucher != null)
            {
                _context.Vouchers.Remove(voucher);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Đã xóa mã giảm giá!";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}