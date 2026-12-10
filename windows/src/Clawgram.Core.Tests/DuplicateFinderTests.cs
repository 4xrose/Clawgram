using System;
using System.Collections.Generic;
using System.Linq;
using Clawgram.Core.Cloud;
using Clawgram.Core.Protocol;
using Xunit;

namespace Clawgram.Core.Tests;

/// <summary>
/// Tests for <see cref="DuplicateFinder"/> — content-identity grouping used by the
/// "Find duplicates" command in Settings.
/// </summary>
public class DuplicateFinderTests
{
	private const string Sum = "0123456789ABCDEF";

	private static long _nextMessageId = 1;

	private static CloudFile File(
		string path,
		long size = 1024,
		string? checksum = Sum,
		DateTimeOffset? date = null,
		long? messageId = null,
		int? partIndex = null,
		IReadOnlyList<CloudFile>? parts = null,
		int expectedParts = 0)
	{
		var meta = new NexaFileMetadata(
			Id: "id:" + path + ":" + (messageId ?? 0),
			VirtualPath: path,
			ChecksumPrefix: checksum,
			UploadedAt: 0,
			Version: 1,
			PartIndex: partIndex);
		return new CloudFile(
			Metadata: meta,
			VirtualPath: path,
			ChatId: 1,
			MessageId: messageId ?? _nextMessageId++,
			FileId: 1,
			RemoteUniqueId: null,
			SizeBytes: size,
			FileName: PathUtil.NameOf(path),
			MimeType: null,
			Date: date ?? DateTimeOffset.UnixEpoch,
			LocalPath: null,
			ThumbnailFileId: null,
			ThumbnailPath: null,
			MiniThumbnail: null,
			Parts: parts,
			ExpectedParts: expectedParts);
	}

	// ---- Empty / single ----------------------------------------------------

	[Fact]
	public void Find_EmptyInput_ReturnsEmptyReport()
	{
		DuplicateReport report = DuplicateFinder.Find(Array.Empty<CloudFile>());

		Assert.True(report.IsEmpty);
		Assert.Equal(0, report.GroupCount);
		Assert.Equal(0, report.ExtraCopies);
		Assert.Equal(0L, report.ReclaimableBytes);
	}

	[Fact]
	public void Find_SingleFile_ReturnsEmptyReport()
	{
		DuplicateReport report = DuplicateFinder.Find(new[] { File("/a.txt") });

		Assert.True(report.IsEmpty);
	}

	// ---- Grouping ---------------------------------------------------------

	[Fact]
	public void Find_TwoCopiesOfSameContent_ReturnsOneGroup()
	{
		CloudFile first = File("/Photos/a.jpg");
		CloudFile second = File("/Backup/a.jpg");

		DuplicateReport report = DuplicateFinder.Find(new[] { first, second });

		DuplicateGroup group = Assert.Single(report.Groups);
		Assert.Equal(2, group.Copies);
		Assert.Equal(1024L, group.SizeBytes);
		Assert.Equal(1024L, group.ReclaimableBytes);
		Assert.Equal(Sum, group.ChecksumPrefix);
		Assert.Equal(1, report.ExtraCopies);
		Assert.Equal(2, report.FileCount);
	}

	[Fact]
	public void Find_DifferentChecksums_AreNotGrouped()
	{
		DuplicateReport report = DuplicateFinder.Find(
			new[] { File("/a.txt", checksum: "AAAAAAAAAAAAAAAA"), File("/b.txt", checksum: "BBBBBBBBBBBBBBBB") });

		Assert.True(report.IsEmpty);
	}

	[Fact]
	public void Find_SameChecksumButDifferentSize_IsNotGrouped()
	{
		// A checksum-prefix collision must not be reported as a duplicate.
		DuplicateReport report = DuplicateFinder.Find(
			new[] { File("/a.txt", size: 10), File("/b.txt", size: 11) });

		Assert.True(report.IsEmpty);
		Assert.NotEqual(
			DuplicateFinder.KeyOf(File("/a.txt", size: 10)),
			DuplicateFinder.KeyOf(File("/b.txt", size: 11)));
	}

	[Fact]
	public void Find_ChecksumComparison_IsCaseInsensitive()
	{
		DuplicateReport report = DuplicateFinder.Find(
			new[]
			{
				File("/a.txt", checksum: "abcdef0123456789"),
				File("/b.txt", checksum: "ABCDEF0123456789"),
			});

		DuplicateGroup group = Assert.Single(report.Groups);
		Assert.Equal("ABCDEF0123456789", group.ChecksumPrefix);
	}

	[Theory]
	[InlineData("/dup/first.txt", "/dup/second.txt", "/dup/third.txt")]
	public void Find_ThreeCopies_ReclaimableCoversTwoCopies(string a, string b, string c)
	{
		DuplicateReport report = DuplicateFinder.Find(new[] { File(a), File(b), File(c) });

		DuplicateGroup group = Assert.Single(report.Groups);
		Assert.Equal(3, group.Copies);
		Assert.Equal(2 * 1024L, group.ReclaimableBytes);
		Assert.Equal(2, report.ExtraCopies);
	}

	// ---- Excluded files ---------------------------------------------------

	[Fact]
	public void Find_MissingChecksum_IsIgnored()
	{
		DuplicateReport report = DuplicateFinder.Find(
			new[] { File("/a.txt", checksum: null), File("/b.txt", checksum: null) });

		Assert.True(report.IsEmpty);
	}

	[Fact]
	public void Find_TooShortChecksum_IsIgnored()
	{
		DuplicateReport report = DuplicateFinder.Find(
			new[] { File("/a.txt", checksum: "ABCD123"), File("/b.txt", checksum: "ABCD123") });

		Assert.True(report.IsEmpty);
		Assert.False(DuplicateFinder.IsCandidate(File("/c.txt", checksum: "ABCD123")));
	}

	[Fact]
	public void Find_ZeroLengthFiles_AreIgnored()
	{
		DuplicateReport report = DuplicateFinder.Find(
			new[] { File("/a/empty.txt", size: 0), File("/b/empty.txt", size: 0) });

		Assert.True(report.IsEmpty);
	}

	[Fact]
	public void Find_IndividualPartsOfSplitUpload_AreIgnored()
	{
		CloudFile part1 = File("/big.bin", size: 4096, partIndex: 1);
		CloudFile part2 = File("/big.bin", size: 4096, partIndex: 2);

		DuplicateReport report = DuplicateFinder.Find(new[] { part1, part2 });

		Assert.True(report.IsEmpty);
	}

	[Fact]
	public void Find_IncompleteSplitUpload_IsIgnored()
	{
		CloudFile part1 = File("/movies/big.mkv", size: 2048, partIndex: 1);
		CloudFile logical = File("/movies/big.mkv", size: 4096, parts: new[] { part1 }, expectedParts: 2);

		DuplicateReport report = DuplicateFinder.Find(new[] { logical });

		Assert.True(report.IsEmpty);
	}

	[Fact]
	public void Find_DuplicateMessageIds_AreCountedOnce()
	{
		CloudFile a = File("/a.txt", messageId: 77);
		CloudFile b = File("/b.txt", messageId: 77);

		DuplicateReport report = DuplicateFinder.Find(new[] { a, b });

		Assert.True(report.IsEmpty);
	}

	// ---- Ordering ---------------------------------------------------------

	[Fact]
	public void Find_GroupsOrderedByLargestSavingFirst()
	{
		CloudFile small1 = File("/s1.txt", size: 10, checksum: "1111111111111111");
		CloudFile small2 = File("/s2.txt", size: 10, checksum: "1111111111111111");
		CloudFile big1 = File("/b1.txt", size: 5000, checksum: "2222222222222222");
		CloudFile big2 = File("/b2.txt", size: 5000, checksum: "2222222222222222");

		DuplicateReport report = DuplicateFinder.Find(new[] { small1, small2, big1, big2 });

		Assert.Equal(2, report.GroupCount);
		Assert.Equal(5000L, report.Groups[0].SizeBytes);
		Assert.Equal(10L, report.Groups[1].SizeBytes);
		Assert.Equal(5010L, report.ReclaimableBytes);
	}

	[Fact]
	public void Find_FilesInGroupAreOldestFirst()
	{
		DateTimeOffset old = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
		DateTimeOffset recent = new(2025, 6, 1, 0, 0, 0, TimeSpan.Zero);

		DuplicateReport report = DuplicateFinder.Find(
			new[] { File("/new/copy.txt", date: recent), File("/old/original.txt", date: old) });

		DuplicateGroup group = Assert.Single(report.Groups);
		Assert.Equal("/old/original.txt", group.Files[0].VirtualPath);
		Assert.Equal("/new/copy.txt", group.Files[1].VirtualPath);
		Assert.Equal("original.txt", group.Name);
	}

	// ---- Aggregates / API shape -------------------------------------------

	[Fact]
	public void Report_AggregatesAcrossGroups()
	{
		CloudFile a1 = File("/a1.txt", size: 100, checksum: "AAAAAAAAAAAAAAAA");
		CloudFile a2 = File("/a2.txt", size: 100, checksum: "AAAAAAAAAAAAAAAA");
		CloudFile a3 = File("/a3.txt", size: 100, checksum: "AAAAAAAAAAAAAAAA");
		CloudFile b1 = File("/b1.txt", size: 50, checksum: "BBBBBBBBBBBBBBBB");
		CloudFile b2 = File("/b2.txt", size: 50, checksum: "BBBBBBBBBBBBBBBB");

		DuplicateReport report = DuplicateFinder.Find(new[] { a1, a2, a3, b1, b2 });

		Assert.Equal(2, report.GroupCount);
		Assert.Equal(3, report.ExtraCopies);
		Assert.Equal(5, report.FileCount);
		Assert.Equal(250L, report.ReclaimableBytes);
	}

	[Fact]
	public void Find_NullInput_Throws()
	{
		Assert.Throws<ArgumentNullException>(() => DuplicateFinder.Find(null!));
	}

	[Fact]
	public void KeyOf_CombinesChecksumAndSize()
	{
		CloudFile file = File("/x.bin", size: 42);

		Assert.Equal(Sum + "|42", DuplicateFinder.KeyOf(file));
	}
}