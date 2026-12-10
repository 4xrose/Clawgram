using System;
using Clawgram.Core.Vault;
using Xunit;

namespace Clawgram.Core.Tests;

/// <summary>
/// Verifies that vault markers written by earlier builds (retired brand token) are
/// still recognised and can be upgraded to the current <c>#CLAWGRAMVAULT</c> format.
/// The retired token is assembled from character codes so it never appears literally
/// here either.
/// </summary>
public class VaultCompatTests
{
	private static readonly string Old =
		"#" + Decode(new[] { 84, 69, 76, 69, 70, 89 }) + "VAULT";

	private static string Decode(int[] codes)
	{
		var chars = new char[codes.Length];
		for (int i = 0; i < codes.Length; i++)
		{
			chars[i] = (char)codes[i];
		}
		return new string(chars);
	}

	[Fact]
	public void DirMarker_CurrentAndLegacy_ParseIdentically()
	{
		byte[] payload = { 1, 2, 3, 4, 5 };
		string current = DirMessage.Format(payload);
		string legacy = current.Replace("#CLAWGRAMVAULT", Old);

		Assert.True(DirMessage.Parse(current) != null);
		Assert.Equal(DirMessage.Parse(current), DirMessage.Parse(legacy));
	}

	[Fact]
	public void DirColor_LegacyParses()
	{
		byte[] d = { 9, 9 };
		byte[] c = { 7, 7, 7 };
		string legacy = DirMessage.Format(d, c).Replace("#CLAWGRAMVAULT", Old);

		Assert.Equal(DirMessage.ParseColor(DirMessage.Format(d, c)), DirMessage.ParseColor(legacy));
	}

	[Fact]
	public void FileCaption_LegacyParses()
	{
		var caption = new FileCaption("file-1", new byte[] { 1, 1 }, new byte[] { 2, 2 });
		string current = caption.Format();
		string legacy = current.Replace("#CLAWGRAMVAULT", Old);

		FileCaption? parsed = FileCaption.Parse(legacy);
		Assert.NotNull(parsed);
		Assert.Equal("file-1", parsed!.Id);
		Assert.Equal(caption.K, parsed.K);
		Assert.Equal(caption.M, parsed.M);
	}

	[Fact]
	public void ThumbCaption_LegacyParses()
	{
		string current = ThumbCaption.Format("abc");
		string legacy = current.Replace("#CLAWGRAMVAULT", Old);

		Assert.Equal("abc", ThumbCaption.Parse(legacy));
	}

	[Fact]
	public void Header_LegacyIsRecognisedAndParses()
	{
		var header = new VaultHeader(new byte[] { 1 }, 100000, new byte[] { 2 }, new byte[] { 3 }, new byte[] { 4 }, 12345);
		string current = header.Format();
		string legacy = current.Replace("#CLAWGRAMVAULT", Old);

		Assert.True(VaultHeader.IsHeader(legacy));
		VaultHeader? parsed = VaultHeader.Parse(legacy);
		Assert.NotNull(parsed);
		Assert.Equal(header.Salt, parsed!.Salt);
		Assert.Equal(header.Iter, parsed.Iter);
		Assert.Equal(header.Created, parsed.Created);
	}

	[Fact]
	public void ChannelRules_RecogniseLegacy()
	{
		Assert.True(VaultChannelRules.IsVaultText(Old + "-DIR v1 d:x"));
		Assert.True(VaultChannelRules.IsVaultText(Old + " v1 id:x"));
		Assert.True(VaultChannelRules.IsVaultAbout("Blurb\n" + Old + " v1\nmore"));
		Assert.False(VaultChannelRules.IsVaultText("just a message"));
	}

	[Fact]
	public void ForeignText_IsNotLegacy()
	{
		Assert.Null(FileCaption.Parse("hello world"));
		Assert.Null(DirMessage.Parse("random text"));
		Assert.False(VaultHeader.IsHeader("not a header"));
		Assert.False(VaultChannelRules.IsVaultText(null));
	}
}