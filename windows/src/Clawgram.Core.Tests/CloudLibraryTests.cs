using System;
using System.Collections.Generic;
using System.Linq;
using Clawgram.Core.Cloud;
using Clawgram.Core.Protocol;
using Xunit;

namespace Clawgram.Core.Tests;

/// <summary>
/// Tests for the framework-agnostic listing helpers extracted from the WinUI layer
/// (<see cref="CloudLibrary"/>).
/// </summary>
public class CloudLibraryTests
{
	private static CloudFile File(
		string path,
		long size = 100,
		string? caption = null,
		DateTimeOffset? date = null)
	{
		var meta = new NexaFileMetadata(
			Id: "id:" + path,
			VirtualPath: path,
			ChecksumPrefix: null,
			UploadedAt: 0,
			Version: 1,
			UserCaption: caption);
		return new CloudFile(
			Metadata: meta,
			VirtualPath: path,
			ChatId: 1,
			MessageId: 1,
			FileId: 1,
			RemoteUniqueId: null,
			SizeBytes: size,
			FileName: PathUtil.NameOf(path),
			MimeType: null,
			Date: date ?? DateTimeOffset.UnixEpoch,
			LocalPath: null,
			ThumbnailFileId: null,
			ThumbnailPath: null,
			MiniThumbnail: null);
	}

	// ---- Matches ----------------------------------------------------------

	[Fact]
	public void Matches_EmptyQuery_IsTrue()
	{
		Assert.True(CloudLibrary.Matches(File("/a/b.txt"), ""));
		Assert.True(CloudLibrary.Matches(File("/a/b.txt"), null));
		Assert.True(CloudLibrary.Matches(File("/a/b.txt"), "   "));
	}

	[Theory]
	[InlineData("report")]
	[InlineData("REPORT")]
	[InlineData("eport")]
	[InlineData("  report  ")]
	public void Matches_NameSubstring_CaseInsensitiveAndTrimmed(string query)
	{
		Assert.True(CloudLibrary.Matches(File("/docs/Quarterly-Report.pdf"), query));
	}

	[Fact]
	public void Matches_Caption_IsConsidered()
	{
		var f = File("/a/notes.txt", caption: "shopping list");
		Assert.True(CloudLibrary.Matches(f, "shopping"));
	}

	[Fact]
	public void Matches_NullCaption_DoesNotThrow()
	{
		Assert.False(CloudLibrary.Matches(File("/a/notes.txt", caption: null), "missing"));
	}

	[Fact]
	public void Matches_NoHit_IsFalse()
	{
		Assert.False(CloudLibrary.Matches(File("/a/report.pdf"), "zzz"));
	}

	// ---- Filter -----------------------------------------------------------

	[Fact]
	public void Filter_EmptyQuery_ReturnsInputUnchanged()
	{
		var files = new[] { File("/a.txt"), File("/b.txt") };
		Assert.Same(files, CloudLibrary.Filter(files, ""));
	}

	[Fact]
	public void Filter_KeepsMatchingInOrder()
	{
		var files = new[] { File("/a/report.txt"), File("/b/other.txt"), File("/c/my-report.md") };
		var result = CloudLibrary.Filter(files, "report").ToList();
		Assert.Equal(2, result.Count);
		Assert.Equal("/a/report.txt", result[0].VirtualPath);
		Assert.Equal("/c/my-report.md", result[1].VirtualPath);
	}

	// ---- Sort -------------------------------------------------------------

	private static readonly CloudFile[] Sample =
	{
		File("/b.bin", size: 30, date: new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero)),
		File("/a.bin", size: 10, date: new DateTimeOffset(2024, 3, 1, 0, 0, 0, TimeSpan.Zero)),
		File("/c.bin", size: 20, date: new DateTimeOffset(2024, 2, 1, 0, 0, 0, TimeSpan.Zero)),
	};

	[Fact]
	public void Sort_ByName_Ascending()
	{
		var names = CloudLibrary.Sort(Sample, CloudSortField.Name, descending: false)
			.Select(f => f.FileName);
		Assert.Equal(new[] { "a.bin", "b.bin", "c.bin" }, names);
	}

	[Fact]
	public void Sort_ByName_Descending()
	{
		var names = CloudLibrary.Sort(Sample, CloudSortField.Name, descending: true)
			.Select(f => f.FileName);
		Assert.Equal(new[] { "c.bin", "b.bin", "a.bin" }, names);
	}

	[Fact]
	public void Sort_BySize_Ascending()
	{
		var sizes = CloudLibrary.Sort(Sample, CloudSortField.Size, descending: false)
			.Select(f => f.SizeBytes);
		Assert.Equal(new long[] { 10, 20, 30 }, sizes);
	}

	[Fact]
	public void Sort_BySize_Descending()
	{
		var sizes = CloudLibrary.Sort(Sample, CloudSortField.Size, descending: true)
			.Select(f => f.SizeBytes);
		Assert.Equal(new long[] { 30, 20, 10 }, sizes);
	}

	[Fact]
	public void Sort_ByDate_Ascending()
	{
		var sizes = CloudLibrary.Sort(Sample, CloudSortField.Date, descending: false)
			.Select(f => f.SizeBytes);
		// Jan(30) < Feb(20) < Mar(10)
		Assert.Equal(new long[] { 30, 20, 10 }, sizes);
	}

	[Fact]
	public void Sort_ByDate_Descending()
	{
		var sizes = CloudLibrary.Sort(Sample, CloudSortField.Date, descending: true)
			.Select(f => f.SizeBytes);
		Assert.Equal(new long[] { 10, 20, 30 }, sizes);
	}

	[Fact]
	public void Sort_AndFilter_Compose()
	{
		var files = new[]
		{
			File("/a/report-b.txt", size: 5),
			File("/a/notes.txt", size: 1),
			File("/a/report-a.txt", size: 9),
		};
		var result = CloudLibrary.Sort(CloudLibrary.Filter(files, "report"), CloudSortField.Size, descending: true)
			.Select(f => f.FileName)
			.ToList();
		Assert.Equal(new[] { "report-a.txt", "report-b.txt" }, result);
	}

	// ---- KeyName / DefaultSort -------------------------------------------

	[Fact]
	public void KeyName_PrefersFileName()
	{
		Assert.Equal("x.txt", CloudLibrary.KeyName(File("/deep/path/x.txt")));
	}

	[Fact]
	public void KeyName_FallsBackToPathLeaf()
	{
		var meta = new NexaFileMetadata("id", "/deep/leaf.txt", null, 0);
		var f = new CloudFile(meta, "/deep/leaf.txt", 1, 1, 1, null, 1, "", null,
			DateTimeOffset.UnixEpoch, null, null, null, null);
		Assert.Equal("leaf.txt", CloudLibrary.KeyName(f));
	}

	[Fact]
	public void DefaultSort_IsDate()
	{
		Assert.Equal(CloudSortField.Date, CloudLibrary.DefaultSort);
	}
}
