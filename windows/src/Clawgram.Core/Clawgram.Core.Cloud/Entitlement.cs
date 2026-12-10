using System;

namespace Clawgram.Core.Cloud;

public sealed record Entitlement(bool Pro, DateTimeOffset? ExpiresAt, string? GrantId, string? Source, string? Message)
{
	/// <summary>
	/// Clawgram is free for everyone. Every feature is unlocked for every account,
	/// on every platform - there is no subscription and no code to redeem.
	/// </summary>
	public bool IsActive => true;

	/// <summary>Legacy "no entitlement" value; kept so older call sites stay valid.</summary>
	public static readonly Entitlement Free = new Entitlement(Pro: false, null, null, null, null);

	/// <summary>The single entitlement every Clawgram user has: everything, free.</summary>
	public static readonly Entitlement Everyone = new Entitlement(Pro: true, null, "clawgram-free", "free", "Clawgram is free for everyone");
}
