using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Clawgram.Core.Vault;

public sealed record VaultMeta(string Name, string Path, long Size, string Mime, long Modified, long Added, int? Width = null, int? Height = null, long? DurationMs = null)
{
	public const int MaxNameChars = 180;

	public const int MaxJsonBytes = 630;

	public const int MaxPathBytes = 240;

	public string ToJson()
	{
		StringBuilder stringBuilder = new StringBuilder("{");
		stringBuilder.Append("\"n\":").Append(Quote(Name));
		stringBuilder.Append(",\"p\":").Append(Quote(Path));
		stringBuilder.Append(",\"s\":").Append(Size.ToString(CultureInfo.InvariantCulture));
		stringBuilder.Append(",\"t\":").Append(Quote(Mime));
		stringBuilder.Append(",\"mt\":").Append(Modified.ToString(CultureInfo.InvariantCulture));
		stringBuilder.Append(",\"ut\":").Append(Added.ToString(CultureInfo.InvariantCulture));
		int? width = Width;
		if (width.HasValue)
		{
			int valueOrDefault = width.GetValueOrDefault();
			stringBuilder.Append(",\"w\":").Append(valueOrDefault.ToString(CultureInfo.InvariantCulture));
		}
		width = Height;
		if (width.HasValue)
		{
			int valueOrDefault2 = width.GetValueOrDefault();
			stringBuilder.Append(",\"h\":").Append(valueOrDefault2.ToString(CultureInfo.InvariantCulture));
		}
		long? durationMs = DurationMs;
		if (durationMs.HasValue)
		{
			long valueOrDefault3 = durationMs.GetValueOrDefault();
			stringBuilder.Append(",\"d\":").Append(valueOrDefault3.ToString(CultureInfo.InvariantCulture));
		}
		return stringBuilder.Append('}').ToString();
	}

	public VaultMeta Fitted()
	{
		VaultMeta vaultMeta = this with
		{
			Name = TruncateName(Name, 180)
		};
		int num = vaultMeta.Name.Length;
		while (Encoding.UTF8.GetByteCount(vaultMeta.ToJson()) > 630 && num > 8)
		{
			num -= 4;
			vaultMeta = vaultMeta with
			{
				Name = TruncateName(Name, num)
			};
		}
		return vaultMeta;
	}

	public static string TruncateName(string name, int max)
	{
		if (name.Length <= max)
		{
			return name;
		}
		int num = name.LastIndexOf('.');
		string text = ((num > 0 && name.Length - num <= 16) ? name.Substring(num) : "");
		int val = Math.Max(1, max - text.Length);
		string text2 = name.Substring(0, name.Length - text.Length);
		string text3 = text2.Substring(0, Math.Min(val, text2.Length));
		if (text3.Length > 0)
		{
			string text4 = text3;
			if (char.IsHighSurrogate(text4[text4.Length - 1]))
			{
				string text5 = text3;
				text3 = text5.Substring(0, text5.Length - 1);
			}
		}
		return text3 + text;
	}

	public static string NormalisePath(string? path)
	{
		IEnumerable<string> values = from p in (path ?? "/").Split('/')
			select p.Trim() into p
			where p.Length > 0 && p != "." && p != ".."
			select p;
		string text = string.Join("/", values);
		if (text.Length != 0)
		{
			return "/" + text;
		}
		return "/";
	}

	public static string ParentOf(string path)
	{
		string text = NormalisePath(path);
		if (text == "/")
		{
			return "/";
		}
		int num = text.LastIndexOf('/');
		if (num > 0)
		{
			return text.Substring(0, num);
		}
		return "/";
	}

	public static string Combine(string folder, string name)
	{
		return NormalisePath(NormalisePath(folder).TrimEnd('/') + "/" + name);
	}

	public static bool IsUnder(string path, string folder)
	{
		string text = NormalisePath(path);
		string text2 = NormalisePath(folder);
		if (!(text2 == "/") && !text.Equals(text2, StringComparison.Ordinal))
		{
			return text.StartsWith(text2 + "/", StringComparison.Ordinal);
		}
		return true;
	}

	public static VaultMeta FromJson(string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement r = jsonDocument.RootElement;
			if (r.ValueKind != JsonValueKind.Object)
			{
				throw new VaultCryptoException("meta: not an object");
			}
			return new VaultMeta(Str("n") ?? throw new VaultCryptoException("meta: missing n"), NormalisePath(Str("p") ?? "/"), Num("s").GetValueOrDefault(), Str("t") ?? "application/octet-stream", Num("mt").GetValueOrDefault(), Num("ut").GetValueOrDefault(), (int?)Num("w"), (int?)Num("h"), Num("d"));
			long? Num(string k)
			{
				if (!r.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number)
				{
					return null;
				}
				long value2;
				return value.TryGetInt64(out value2) ? value2 : ((long)value.GetDouble());
			}
			string? Str(string k)
			{
				if (!r.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.String)
				{
					return null;
				}
				return value.GetString();
			}
		}
		catch (JsonException inner)
		{
			throw new VaultCryptoException("meta: bad json", inner);
		}
	}

	private static string Quote(string s)
	{
		StringBuilder stringBuilder = new StringBuilder("\"");
		foreach (char c in s)
		{
			switch (c)
			{
			case '"':
				stringBuilder.Append("\\\"");
				continue;
			case '\\':
				stringBuilder.Append("\\\\");
				continue;
			case '\n':
				stringBuilder.Append("\\n");
				continue;
			case '\r':
				stringBuilder.Append("\\r");
				continue;
			case '\t':
				stringBuilder.Append("\\t");
				continue;
			case '\b':
				stringBuilder.Append("\\b");
				continue;
			case '\f':
				stringBuilder.Append("\\f");
				continue;
			}
			if (c < ' ')
			{
				StringBuilder stringBuilder2 = stringBuilder.Append("\\u");
				int num = c;
				stringBuilder2.Append(num.ToString("x4", CultureInfo.InvariantCulture));
			}
			else
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.Append('"').ToString();
	}
}
