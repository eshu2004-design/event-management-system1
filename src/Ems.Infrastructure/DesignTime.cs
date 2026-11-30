using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Ems.Infrastructure;

public sealed class DesignTime : IDesignTimeDbContextFactory<Database>
{
    public Database CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<Database>()
                .UseSqlServer("Server=localhost;Database=EmsDesignTime;Integrated Security=true")
                .Options
        );
}
