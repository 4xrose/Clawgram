using System;
using System.Globalization;

namespace Clawgram.Core.Cloud;

/// <summary>
/// Builds the public <c>t.me</c> message link for the Telegram message that stores a cloud file.
/// The link only resolves for people who are members of that chat - the cloud lives in the
/// user's own Telegram chats, so this is a "members only" link, not a public file host.
/// </summary>
public static class MessageLink
{
	/// <summary>
	/// Returns <c>https://t.me/c/&lt;chat&gt;/&lt;message&gt;</c> for a stored message,
	/// or <c>null</c> when the file has no backing message to link to.
	/// </summary>
	public static string? For(long chatId, long messageId)
	{
		if (chatId == 0 || messageId <= 0)
		{
			return null;
		}
		string id = chatId.ToString(CultureInfo.InvariantCulture);
		if (id.StartsWith("-100", StringComparison.Ordinal))
		{
			// channel / supergroup: t.me/c/ uses the id with the "-100" prefix removed
			id = id.Substring(4);
		}
		else if (id.StartsWith("-", StringComparison.Ordinal))
		{
			// basic group: t.me/c/ uses the absolute value
			id = id.Substring(1);
		}
		return "https://t.me/c/" + id + "/" + messageId.ToString(CultureInfo.InvariantCulture);
	}
}
