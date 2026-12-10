using System.Threading;

namespace Clawgram.Core.Vault;

public static class VaultChatRegistry
{
	private static long _chatId;

	public static long ChatId => Interlocked.Read(in _chatId);

	public static void Remember(long chatId)
	{
		Interlocked.Exchange(ref _chatId, chatId);
	}

	public static void Forget()
	{
		Interlocked.Exchange(ref _chatId, 0L);
	}

	public static bool IsVaultChat(long chatId)
	{
		if (chatId != 0L)
		{
			return chatId == ChatId;
		}
		return false;
	}
}
