using System;
using System.Collections.Generic;

namespace Clawgram.Core.Vault;

internal static class VaultFields
{
	public static Dictionary<string, string> Parse(string rest)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		string[] array = rest.Split(new char[4] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			int num = text.IndexOf(':');
			if (num > 0)
			{
				dictionary[text.Substring(0, num)] = text.Substring(num + 1);
			}
		}
		return dictionary;
	}
}
