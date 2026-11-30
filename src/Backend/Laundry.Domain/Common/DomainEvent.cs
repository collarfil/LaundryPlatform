namespace Laundry.Domain.Common;

public abstract record DomainEvent(DateTimeOffset OccurredAtUtc);