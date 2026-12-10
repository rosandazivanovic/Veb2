using System;
using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace UserService.Data
{
    /// <summary>
    /// Koristi se samo za Add-Migration / Update-Database. Connection string se čita iz appsettings.json
    /// servisa (ili varijable okruženja ConnectionStrings__DefaultConnection), isto kao u radu servisa,
    /// pa migracije rade na svakom računaru bez izmjene koda.
    /// </summary>
    public class UserDbContextFactory : IDesignTimeDbContextFactory<UserDbContext>
    {
        public UserDbContext CreateDbContext(string[] args)
        {
            var config = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true)
                .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true)
                .AddEnvironmentVariables()
                .Build();

            var connectionString = config.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException(
                    "Nedostaje ConnectionStrings:DefaultConnection u appsettings.json servisa (primjer: appsettings.example.json, baza UserServiceDB).");

            var optionsBuilder = new DbContextOptionsBuilder<UserDbContext>();
            optionsBuilder.UseSqlServer(connectionString);
            return new UserDbContext(optionsBuilder.Options);
        }
    }
}
