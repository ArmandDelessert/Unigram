//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Microsoft.Graphics.Canvas.Text;
using Telegram.Native;

namespace Telegram.Common
{
    /// <summary>
    /// Win2D text in a XAML font family. A family that names a font file, as
    /// <c>ms-appx:///Assets/Fonts/Telegram.ttf#Telegram</c> does, is loaded natively and never
    /// reaches Win2D as a URI: Win2D opens one through StorageFile and waits on it on the calling
    /// thread, and unpackaged that call pumps messages, which XAML fail-fasts on inside layout.
    /// </summary>
    public static class CanvasFonts
    {
        /// <remarks>
        /// Never set <see cref="CanvasTextFormat.FontFamily"/> on the result: Win2D drops the font
        /// collection with it. Every other property is safe.
        /// </remarks>
        public static CanvasTextFormat CreateTextFormat(string family)
        {
            if (IsPackaged(family))
            {
                // Null when the file is missing, and then the system's choice, as Win2D would have
                // made for a family it could not find.
                return NativeUtils.CreateCanvasTextFormat(family) as CanvasTextFormat ?? new CanvasTextFormat
                {
                    FontFamily = string.Empty
                };
            }

            return new CanvasTextFormat
            {
                FontFamily = family ?? string.Empty
            };
        }

        public static void SetFontFamily(CanvasTextLayout layout, int characterIndex, int characterCount, string family)
        {
            if (IsPackaged(family))
            {
                NativeUtils.SetCanvasFontFamily(layout, characterIndex, characterCount, family);
            }
            else
            {
                layout.SetFontFamily(characterIndex, characterCount, family ?? string.Empty);
            }
        }

        /// <summary>
        /// Whether a family is installed on the system, by any of its localized names.
        /// </summary>
        public static bool IsInstalled(string family)
        {
            return !string.IsNullOrEmpty(family) && NativeUtils.IsFontFamilyInstalled(family);
        }

        private static bool IsPackaged(string family)
        {
            return family != null && family.IndexOf('#') >= 0;
        }
    }
}
