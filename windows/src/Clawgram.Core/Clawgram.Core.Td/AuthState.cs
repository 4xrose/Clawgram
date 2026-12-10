namespace Clawgram.Core.Td;

public sealed record AuthState(AuthStep Step, string? QrLink = null, string? PasswordHint = null, string? CodeDeliveredTo = null, string? CodeKind = null, int CodeLength = 0);
