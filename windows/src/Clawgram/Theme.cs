using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Clawgram;

public static class Theme
{
	private static FrameworkElement? _root;

	private static AppWindow? _window;

	private static bool _refreshing;

	private static readonly Dictionary<string, Dictionary<object, object>> Paper = new Dictionary<string, Dictionary<object, object>>();

	private static readonly Dictionary<string, string> LightOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["6CCB98"] = "3F9E6E",
		["A08CFF"] = "7A5AF0",
		["FF9C5C"] = "E0752E",
		["7FA6FF"] = "3F6FE8",
		["E0BC62"] = "B08A2E",
		["5ED0C6"] = "2FA39A",
		["A9A7A2"] = "6E6C67",
		["F5B83D"] = "C98A12",
		["5B8CFF"] = "3F6FE8",
		["8A8883"] = "8C8A85",
		["F2A33A"] = "D98A1E",
		["FF6B5E"] = "E5483B"
	};

	public static bool IsDark { get; private set; } = true;

	public static ElementTheme Element
	{
		get
		{
			if (!IsDark)
			{
				return ElementTheme.Light;
			}
			return ElementTheme.Dark;
		}
	}

	public static bool IsGlass { get; private set; }

	public static string ContainerAlpha
	{
		get
		{
			if (!IsDark)
			{
				return "1A";
			}
			return "24";
		}
	}

	public static event Action? Changed;

	public static void Attach(FrameworkElement root, AppWindow window)
	{
		_root = root;
		_window = window;
		root.ActualThemeChanged += (FrameworkElement _, object _) =>
		{
			Sync();
		};
		Apply(AppSettings.Current.Theme);
	}

	public static void Apply(AppTheme theme)
	{
		if ((object)_root != null)
		{
			FrameworkElement root = _root;
			root.RequestedTheme = theme switch
			{
				AppTheme.Light => ElementTheme.Light, 
				AppTheme.Dark => ElementTheme.Dark, 
				_ => ElementTheme.Default, 
			};
			Sync();
		}
	}

	private static void Sync()
	{
		Sync(force: false);
	}

	private static void Sync(bool force)
	{
		if ((object)_root != null && !_refreshing)
		{
			bool flag = _root.ActualTheme == ElementTheme.Dark;
			bool flag2 = flag != IsDark;
			IsDark = flag;
			StyleCaptionButtons();
			if (flag2 | force)
			{
				Changed?.Invoke();
			}
		}
	}

	public static void SetGlass(bool on)
	{
		if ((object)_root == null || on == IsGlass)
		{
			return;
		}
		ResourceDictionary resources = Application.Current.Resources;
		ResourceDictionary resourceDictionary = null;
		if (on)
		{
			try
			{
				resourceDictionary = new ResourceDictionary
				{
					Source = new Uri("ms-appx:///Themes/SilverGlass.xaml")
				};
			}
			catch (Exception e)
			{
				CrashLog.Write("glass", e);
				return;
			}
		}
		string[] array = new string[2] { "Light", "Dark" };
		foreach (string key in array)
		{
			if (!resources.ThemeDictionaries.TryGetValue(key, out var value) || !(value is ResourceDictionary resourceDictionary2))
			{
				continue;
			}
			if (on)
			{
				if (!resourceDictionary.ThemeDictionaries.TryGetValue(key, out var value2) || !(value2 is ResourceDictionary resourceDictionary3))
				{
					continue;
				}
				if (!Paper.TryGetValue(key, out Dictionary<object, object> value3))
				{
					value3 = (Paper[key] = new Dictionary<object, object>());
				}
				foreach (KeyValuePair<object, object> item in resourceDictionary3.ToList())
				{
					if (!value3.ContainsKey(item.Key) && resourceDictionary2.TryGetValue(item.Key, out var value4))
					{
						value3[item.Key] = value4;
					}
					resourceDictionary3.Remove(item.Key);
					resourceDictionary2[item.Key] = item.Value;
				}
			}
			else
			{
				if (!Paper.TryGetValue(key, out Dictionary<object, object> value5))
				{
					continue;
				}
				foreach (KeyValuePair<object, object> item2 in value5)
				{
					resourceDictionary2[item2.Key] = item2.Value;
				}
			}
		}
		IsGlass = on;
		Reresolve();
	}

	private static void Reresolve()
	{
		if ((object)_root != null)
		{
			ElementTheme requestedTheme = _root.RequestedTheme;
			_refreshing = true;
			try
			{
				_root.RequestedTheme = ((_root.ActualTheme == ElementTheme.Dark) ? ElementTheme.Light : ElementTheme.Dark);
				_root.RequestedTheme = requestedTheme;
			}
			finally
			{
				_refreshing = false;
			}
			Sync(force: true);
		}
	}

	private static void StyleCaptionButtons()
	{
		AppWindowTitleBar appWindowTitleBar = _window?.TitleBar;
		if ((object)appWindowTitleBar != null)
		{
			Color value = (IsDark ? Colors.White : Colors.Black);
			appWindowTitleBar.ButtonBackgroundColor = Colors.Transparent;
			appWindowTitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
			appWindowTitleBar.ButtonForegroundColor = value;
			appWindowTitleBar.ButtonHoverForegroundColor = value;
			appWindowTitleBar.ButtonPressedForegroundColor = value;
			appWindowTitleBar.ButtonHoverBackgroundColor = (IsDark ? Color.FromArgb(24, byte.MaxValue, byte.MaxValue, byte.MaxValue) : Color.FromArgb(18, 0, 0, 0));
			appWindowTitleBar.ButtonPressedBackgroundColor = (IsDark ? Color.FromArgb(40, byte.MaxValue, byte.MaxValue, byte.MaxValue) : Color.FromArgb(32, 0, 0, 0));
			appWindowTitleBar.ButtonInactiveForegroundColor = (IsDark ? Color.FromArgb(byte.MaxValue, 138, 136, 131) : Color.FromArgb(byte.MaxValue, 140, 138, 133));
		}
	}

	public static Brush Brush(string key)
	{
		ResourceDictionary resources = Application.Current.Resources;
		if (resources.ThemeDictionaries.TryGetValue(IsDark ? "Dark" : "Light", out var value) && value is ResourceDictionary resourceDictionary && resourceDictionary.TryGetValue(key, out var value2) && value2 is Brush result)
		{
			return result;
		}
		return (Brush)resources[key];
	}

	public static string Accent(string hex)
	{
		hex = hex.TrimStart('#');
		if (IsDark || !LightOf.TryGetValue(hex, out string value))
		{
			return hex;
		}
		return value;
	}
}
