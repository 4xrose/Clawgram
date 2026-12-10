using System;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Clawgram.ViewModels;

public static class Brushes
{
	public static Color Parse(string hex)
	{
		hex = hex.TrimStart('#');
		if (hex.Length == 6)
		{
			hex = "FF" + hex;
		}
		uint num = Convert.ToUInt32(hex, 16);
		return Color.FromArgb((byte)(num >> 24), (byte)(num >> 16), (byte)(num >> 8), (byte)num);
	}

	public static SolidColorBrush Solid(string hex)
	{
		return new SolidColorBrush(Parse(hex));
	}

	public static Brush Resource(string key)
	{
		return Theme.Brush(key);
	}
}
