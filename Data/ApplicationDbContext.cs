using Microsoft.EntityFrameworkCore;
using WebQuanLyKhachSan.Models; 

namespace WebQuanLyKhachSan.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        public DbSet<User> Users { get; set; }
        public DbSet<Room> Rooms { get; set; }
        public DbSet<Booking> Bookings { get; set; }
        public DbSet<Voucher> Vouchers { get; set; }
        public DbSet<Review> Reviews { get; set; }
        public DbSet<JobPosting> JobPostings { get; set; }
        public DbSet<JobApplication> JobApplications { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Booking>().Property(b => b.DepositAmount).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Booking>().Property(b => b.DiscountAmount).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Booking>().Property(b => b.TotalPrice).HasColumnType("decimal(18,2)");

            modelBuilder.Entity<Voucher>().Property(v => v.DiscountPercent).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Voucher>().Property(v => v.MaxDiscountAmount).HasColumnType("decimal(18,2)");
        }
    }
}
