using Clawgram.Core.Cloud;
using Xunit;

namespace Clawgram.Core.Tests;

/// <summary>
/// Tests for the shareable message link builder (<see cref="MessageLink"/>).
/// </summary>
public class MessageLinkTests
{
	[Theory]
	// channel / supergroup: the "-100" prefix is stripped for t.me/c/
	[InlineData(-1001234567890L, 42L, "https://t.me/c/1234567890/42")]
	// private chat (positive id) is used as-is
	[InlineData(777000123L, 9L, "https://t.me/c/777000123/9")]
	// basic group (small negative id) uses the absolute value
	[InlineData(-555001L, 7L, "https://t.me/c/555001/7")]
	// Saved Messages (own user id)
	[InlineData(111222333L, 1000000L, "https://t.me/c/111222333/1000000")]
	public void For_ValidIds_BuildsTMeCLink(long chatId, long messageId, string expected)
	{
		Assert.Equal(expected, MessageLink.For(chatId, messageId));
	}

	[Theory]
	[InlineData(0L, 42L)] // no chat
	[InlineData(-1001234567890L, 0L)] // no message
	[InlineData(0L, 0L)] // neither
	[InlineData(12345L, -3L)] // negative message id is not a message
	public void For_MissingIds_ReturnsNull(long chatId, long messageId)
	{
		Assert.Null(MessageLink.For(chatId, messageId));
	}
}
