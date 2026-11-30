using Laundry.Application.Abstractions;
using Laundry.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Infrastructure.Persistence.Repositories;

public sealed class UserRepository(LaundryDbContext dbContext) : IUserRepository
{
    public async Task AddAsync(AppUser user, CancellationToken cancellationToken = default) =>
        await dbContext.Users.AddAsync(user, cancellationToken);

    public Task<AppUser?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        dbContext.Users
            .FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);

    public Task<AppUser?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        var normalizedUsername = username.Trim().ToLowerInvariant();
        return dbContext.Users
            .FirstOrDefaultAsync(x => x.Username == normalizedUsername, cancellationToken);
    }

    public async Task<IReadOnlyList<AppUser>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await dbContext.Users
            .OrderBy(x => x.FullName)
            .ToListAsync(cancellationToken);
}