using System;
using System.Runtime.InteropServices;

namespace Clawgram.Core.Td;

internal static class TdJson
{
	private const string Lib = "tdjson";

	[DllImport("tdjson", CallingConvention = CallingConvention.Cdecl)]
	public static extern int td_create_client_id();

	[DllImport("tdjson", CallingConvention = CallingConvention.Cdecl)]
	public static extern void td_send(int clientId, [MarshalAs(UnmanagedType.LPUTF8Str)] string request);

	[DllImport("tdjson", CallingConvention = CallingConvention.Cdecl)]
	public static extern nint td_receive(double timeout);

	[DllImport("tdjson", CallingConvention = CallingConvention.Cdecl)]
	public static extern nint td_execute([MarshalAs(UnmanagedType.LPUTF8Str)] string request);

	public static string? Receive(double timeout)
	{
		nint num = td_receive(timeout);
		if (num != IntPtr.Zero)
		{
			return Marshal.PtrToStringUTF8(num);
		}
		return null;
	}

	public static string? Execute(string request)
	{
		nint num = td_execute(request);
		if (num != IntPtr.Zero)
		{
			return Marshal.PtrToStringUTF8(num);
		}
		return null;
	}
}
