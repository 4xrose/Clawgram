using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Clawgram.Core.Td;

public static class TdJsonExtensions
{
	public static string Type(this JsonElement e)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("@type", out var value))
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	public static JsonElement? Obj(this JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		return value;
	}

	public static string Str(this JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	public static long Long(this JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value))
		{
			return 0L;
		}
		long value2;
		long result;
		return value.ValueKind switch
		{
			JsonValueKind.Number => value.TryGetInt64(out value2) ? value2 : ((long)value.GetDouble()), 
			JsonValueKind.String => long.TryParse(value.GetString(), out result) ? result : 0, 
			_ => 0L, 
		};
	}

	public static int Int(this JsonElement e, string name)
	{
		return (int)e.Long(name);
	}

	public static bool Bool(this JsonElement e, string name)
	{
		if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	public static IEnumerable<JsonElement> Arr(this JsonElement e, string name)
	{
		JsonElement value;
		return (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.Array) ? value.EnumerateArray() : default(JsonElement.ArrayEnumerator);
	}

	public static byte[]? Bytes(this JsonElement e, string name)
	{
		string text = e.Str(name);
		if (text.Length == 0)
		{
			return null;
		}
		try
		{
			return Convert.FromBase64String(text);
		}
		catch (FormatException)
		{
			return null;
		}
	}
}
