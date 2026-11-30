using Laundry.Domain.Common;

namespace Laundry.Application.Abstractions;

public interface IUserRepository
{
    Task AddAsync(AppUser user, CancellationToken cancellationToken = default);

    Task<AppUser?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<AppUser?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AppUser>> GetAllAsync(CancellationToken cancellationToken = default);
}