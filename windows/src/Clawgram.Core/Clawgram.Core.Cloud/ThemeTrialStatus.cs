namespace Clawgram.Core.Cloud;

public sealed record ThemeTrialStatus(string? Platform, long? StartedAt, bool Expired, bool Allowed, long RemainingMs, long ServerNow, bool Pro);
