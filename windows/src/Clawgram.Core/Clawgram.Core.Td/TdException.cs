using System;
using System.Text.RegularExpressions;

namespace Clawgram.Core.Td;

public sealed class TdException(int code, string message) : Exception(message)
{
	public int Code { get; } = code;

	public string Friendly => Describe(Message);

	public string FolderFriendly => Describe(Message, creatingFolder: true);

	public static string Describe(string message, bool creatingFolder = false)
	{
		if (message.StartsWith("PHONE_NUMBER_INVALID", StringComparison.Ordinal))
		{
			return "That phone number isn't valid. Include the country code, e.g. +1 555 123 4567.";
		}
		if (message.StartsWith("PHONE_CODE_INVALID", StringComparison.Ordinal))
		{
			return "That code isn't right. Check the message from Telegram and try again.";
		}
		if (message.StartsWith("PHONE_CODE_EXPIRED", StringComparison.Ordinal))
		{
			return "That code has expired. Request a new one.";
		}
		if (message.StartsWith("PASSWORD_HASH_INVALID", StringComparison.Ordinal))
		{
			return "Wrong password. Try again.";
		}
		if (message.Contains("FLOOD_WAIT", StringComparison.Ordinal) || message.StartsWith("Too Many Requests", StringComparison.Ordinal))
		{
			return (creatingFolder ? "Telegram is limiting how fast new folders can be made. " : "Telegram is limiting requests right now. ") + RetryIn(RetrySeconds(message));
		}
		if (message.Contains("CHANNELS_TOO_MUCH", StringComparison.Ordinal) || message.Contains("CHANNELS_ADMIN_LOCATED_TOO_MUCH", StringComparison.Ordinal))
		{
			return "Your Telegram account has joined too many groups and channels (Telegram's limit is about 500). Leave a few old groups/channels in Telegram, then try again.";
		}
		if (message.Contains("USER_RESTRICTED", StringComparison.Ordinal) || message.Contains("PEER_FLOOD", StringComparison.Ordinal))
		{
			return "Telegram has temporarily restricted this account from creating groups. Try again later.";
		}
		return message;
	}

	public static int RetrySeconds(string message)
	{
		Match match = Regex.Match(message, "(?:retry after|FLOOD_WAIT_)\\s*(\\d+)", RegexOptions.IgnoreCase);
		if (!match.Success || !int.TryParse(match.Groups[1].Value, out var result))
		{
			return 0;
		}
		return result;
	}

	private static string RetryIn(int seconds)
	{
		if (seconds <= 0)
		{
			return "Wait a moment and try again.";
		}
		int num = (seconds + 59) / 60;
		if (num < 90)
		{
			if (num != 1)
			{
				return $"Try again in {num} minutes.";
			}
			return "Try again in 1 minute.";
		}
		int value = (num + 59) / 60;
		return $"Try again in {value} hours.";
	}
}
