using BCrypt.Net;
using Microsoft.EntityFrameworkCore;
using YourMvcProject.Data;
using YourMvcProject.Models;

namespace YourMvcProject.Services
{
    public class AuthService
    {
        private readonly ApplicationDbContext _db;
        public AuthService(ApplicationDbContext db) => _db = db;

        public async Task<bool> EmailExists(string email) =>
            await _db.Users.AnyAsync(x => x.Email == email);

        public string HashPassword(string plain) =>
            BCrypt.Net.BCrypt.HashPassword(plain, workFactor: 12);

        public bool Verify(string plain, string hash) =>
            BCrypt.Net.BCrypt.Verify(plain, hash);

        public async Task<User?> FindByEmail(string email) =>
            await _db.Users.FirstOrDefaultAsync(x => x.Email == email);
    }
}