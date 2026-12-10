using System;

namespace Clawgram.Core.Sync;

public sealed record CloudItem(string Id, string Folder, string Name, long Size, DateTimeOffset Date, object? Source = null);
