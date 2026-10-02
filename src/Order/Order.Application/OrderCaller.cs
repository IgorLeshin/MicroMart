namespace Order.Application;

// Who is calling an order endpoint: the sub claim and whether the token
// carries the admin realm role.
public sealed record OrderCaller(Guid UserId, bool IsAdmin);
