using Microsoft.EntityFrameworkCore;

namespace PrivacyPipe.Infrastructure.Persistence;

public sealed class PrivacyPipeDbContext(DbContextOptions<PrivacyPipeDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("privacypipe");
    }
}
