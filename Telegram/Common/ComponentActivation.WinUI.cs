//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

#if CSWINRT3_0
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using WindowsRuntime.InteropServices;

namespace Telegram.Common
{
    /// <summary>
    /// Activates the runtime classes of the component .dlls that ship beside the app. Left to
    /// CsWinRT, a class nothing registers costs a failed RoGetActivationFactory and then a guess at
    /// its .dll from the class name, longest namespace first: every class in
    /// Microsoft.Graphics.Canvas.Effects searches the whole DLL path for
    /// Microsoft.Graphics.Canvas.Effects.dll before it tries Microsoft.Graphics.Canvas.dll, and a
    /// name that failed is not remembered, so each class pays it again - 5-15 ms apiece, mostly on
    /// the UI thread during startup.
    /// </summary>
    internal static unsafe partial class ComponentActivation
    {
        private const int REGDB_E_CLASSNOTREG = unchecked((int)0x80040154);

        private static readonly Guid IID_IActivationFactory = new(0x00000035, 0x0000, 0x0000, 0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46);

        private static readonly Component Canvas = new("Microsoft.Graphics.Canvas.dll");
        private static readonly Component Native = new("Telegram.Native.dll");
        private static readonly Component Calls = new("Telegram.Native.Calls.dll");
        private static readonly Component Widgets = new("Telegram.Native.Widgets.dll");

        /// <summary>
        /// Once, before the first activation: CsWinRT takes one handler per process.
        /// </summary>
        public static void Register()
        {
            WindowsRuntimeActivationFactory.SetWindowsRuntimeActivationHandler(GetActivationFactory);
        }

        /// <summary>
        /// A failure hands the class back to CsWinRT's own lookup, so a class this maps wrongly is
        /// slower, never missing.
        /// </summary>
        private static int GetActivationFactory(string runtimeClassName, in Guid iid, out void* activationFactory)
        {
            activationFactory = null;

            var component = Resolve(runtimeClassName);
            if (component == null)
            {
                return REGDB_E_CLASSNOTREG;
            }

            return component.GetActivationFactory(runtimeClassName, in iid, out activationFactory);
        }

        // The namespaces each .dll's IDL declares. Telegram.Native.dll has every Telegram.Native
        // namespace but these two.
        private static Component Resolve(string runtimeClassName)
        {
            if (runtimeClassName.StartsWith("Microsoft.Graphics.Canvas.", StringComparison.Ordinal))
            {
                return Canvas;
            }
            else if (runtimeClassName.StartsWith("Telegram.Native.", StringComparison.Ordinal))
            {
                if (runtimeClassName.StartsWith("Telegram.Native.Calls.", StringComparison.Ordinal))
                {
                    return Calls;
                }
                else if (runtimeClassName.StartsWith("Telegram.Native.Widgets.", StringComparison.Ordinal))
                {
                    return Widgets;
                }

                return Native;
            }

            return null;
        }

        // 24 bytes on 64-bit, 20 on 32-bit; pointer aligned.
        private struct HSTRING_HEADER
        {
            private fixed long _reserved[3];
        }

        [LibraryImport("api-ms-win-core-winrt-string-l1-1-0.dll")]
        private static partial int WindowsCreateStringReference(char* sourceString, uint length, HSTRING_HEADER* header, void** hstring);

        private sealed class Component
        {
            private readonly string _fileName;
            private readonly object _lock = new();

            // DllGetActivationFactory, once loaded.
            private IntPtr _entry;
            private bool _failed;

            public Component(string fileName)
            {
                _fileName = fileName;
            }

            public int GetActivationFactory(string runtimeClassName, in Guid iid, out void* activationFactory)
            {
                activationFactory = null;

                var entry = Volatile.Read(ref _entry);
                if (entry == IntPtr.Zero && !TryLoad(out entry))
                {
                    return REGDB_E_CLASSNOTREG;
                }

                void* factory;
                int hresult;

                // CsWinRT's own HSTRING marshalling is not in its reference assembly. A string
                // reference needs no free: it borrows the pinned, null-terminated characters.
                HSTRING_HEADER header;
                void* hstring;

                fixed (char* name = runtimeClassName)
                {
                    hresult = WindowsCreateStringReference(name, (uint)runtimeClassName.Length, &header, &hstring);
                    if (hresult < 0)
                    {
                        return hresult;
                    }

                    hresult = ((delegate* unmanaged[Stdcall]<void*, void**, int>)entry)(hstring, &factory);
                }

                if (hresult < 0)
                {
                    return hresult;
                }

                if (iid == IID_IActivationFactory)
                {
                    activationFactory = factory;
                    return 0;
                }

                hresult = Marshal.QueryInterface((IntPtr)factory, in iid, out var result);
                Marshal.Release((IntPtr)factory);

                if (hresult >= 0)
                {
                    activationFactory = (void*)result;
                }

                return hresult;
            }

            private bool TryLoad(out IntPtr entry)
            {
                lock (_lock)
                {
                    entry = _entry;

                    if (entry == IntPtr.Zero && !_failed)
                    {
                        // A full path, which LoadLibraryEx opens without searching, and with the
                        // altered search order that finds the .dll's own imports beside it.
                        if (NativeLibrary.TryLoad(Path.Combine(AppContext.BaseDirectory, _fileName), out var module) && NativeLibrary.TryGetExport(module, "DllGetActivationFactory", out entry))
                        {
                            Volatile.Write(ref _entry, entry);
                        }
                        else
                        {
                            _failed = true;
                        }
                    }

                    return entry != IntPtr.Zero;
                }
            }
        }
    }
}
#endif
