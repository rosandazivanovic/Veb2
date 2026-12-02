using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading.Tasks;
using UserService.Models;

namespace UserService.Data
{
    public static class DbSeeder
    {
        /// <summary>
        /// Kreira prvog admina samo ako u bazi nema nijednog. Podaci dolaze iz konfiguracije
        /// (AdminSeed:Email i AdminSeed:Password), a ne iz koda, pa nema ugrađene lozinke u repozitoriju.
        /// </summary>
        public static async Task SeedAdminAsync(UserDbContext context, IConfiguration configuration, ILogger logger)
        {
            if (await context.Users.AnyAsync(u => u.Role == "admin"))
                return;

            var email = configuration["AdminSeed:Email"]?.Trim();
            var password = configuration["AdminSeed:Password"];

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            {
                logger.LogWarning(
                    "U bazi nema admin naloga, a AdminSeed:Email i AdminSeed:Password nisu podešeni u appsettings.json. Admin nije kreiran.");
                return;
            }

            if (password.Length < 8)
            {
                logger.LogWarning("AdminSeed:Password mora imati najmanje 8 karaktera. Admin nije kreiran.");
                return;
            }

            if (await context.Users.AnyAsync(u => u.Email == email))
            {
                logger.LogWarning("Korisnik sa emailom iz AdminSeed:Email već postoji (nije admin). Admin nije kreiran.");
                return;
            }

            context.Users.Add(new User
            {
                Name = "Administrator",
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                Role = "admin",
                CreatedAt = DateTime.UtcNow
            });

            try
            {
                await context.SaveChangesAsync();
                logger.LogInformation("Kreiran je početni admin nalog ({Email}).", email);
            }
            catch (DbUpdateException ex)
            {
                // Više instanci servisa se pokreće istovremeno: druga je već upisala admina
                // (jedinstveni indeks na Email). To nije greška, samo nastavljamo.
                logger.LogInformation(ex, "Admin nalog je u međuvremenu kreirala druga instanca servisa.");
            }
        }
    }
}
