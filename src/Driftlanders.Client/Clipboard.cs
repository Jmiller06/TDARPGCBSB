using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Driftlanders.Client;

/// <summary>
/// The system clipboard, through the SDL2 library MonoGame already ships
/// (MonoGame has no clipboard API of its own). Every call is safe to make:
/// if the library can't be reached, reading gives "" and writing does nothing.
/// </summary>
public static class Clipboard
{
    const string Lib = "SDL2";

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SDL_GetClipboardText();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int SDL_SetClipboardText(IntPtr utf8);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern void SDL_free(IntPtr memory);

    static Clipboard()
    {
        // The library's file name differs by system; try each next to the game and on the system.
        NativeLibrary.SetDllImportResolver(typeof(Clipboard).Assembly, (name, assembly, path) =>
        {
            if (name != Lib) return IntPtr.Zero;
            foreach (var file in new[] { "SDL2.dll", "libSDL2-2.0.so.0", "libSDL2-2.0.0.dylib", "SDL2" })
                if (NativeLibrary.TryLoad(file, assembly, path ?? DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.SafeDirectories, out var handle)) return handle;
            return IntPtr.Zero;
        });
    }

    public static string GetText()
    {
        try
        {
            IntPtr p = SDL_GetClipboardText();
            if (p == IntPtr.Zero) return "";
            string text = Marshal.PtrToStringUTF8(p) ?? "";
            SDL_free(p);
            return text;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return ""; }
    }

    public static void SetText(string text)
    {
        IntPtr p = IntPtr.Zero;
        try
        {
            p = Marshal.StringToCoTaskMemUTF8(text);
            SDL_SetClipboardText(p);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        finally { if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p); }
    }
}
