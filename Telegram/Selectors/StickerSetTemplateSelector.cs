//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using Telegram.ViewModels.Drawers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Telegram.Selectors
{
    public partial class StickerSetTemplateSelector : DataTemplateSelector
    {
        public DataTemplate GroupTemplate { get; set; }
        public DataTemplate IconTemplate { get; set; }
        public DataTemplate ItemTemplate { get; set; }

        protected override DataTemplate SelectTemplateCore(object item, DependencyObject container)
        {
            if (item is StickerSetViewModel stickerSet)
            {
                return SelectStickerSet(stickerSet.Name);
            }
            else if (item is StickerGroup group)
            {
                return SelectStickerSet(group.Name);
            }
            else if (item is AnimationsCollection animations)
            {
                if (string.Equals(animations.Name, "tg/recentlyUsed", StringComparison.OrdinalIgnoreCase))
                {
                    return IconTemplate ?? ItemTemplate;
                }
                else if (string.Equals(animations.Name, "tg/trending", StringComparison.OrdinalIgnoreCase))
                {
                    return IconTemplate ?? ItemTemplate;
                }
            }

            return ItemTemplate;
        }

        private DataTemplate SelectStickerSet(string name)
        {
            if (string.Equals(name, "tg/recentlyUsed", StringComparison.OrdinalIgnoreCase))
            {
                return IconTemplate ?? ItemTemplate;
            }
            else if (string.Equals(name, "tg/favedStickers", StringComparison.OrdinalIgnoreCase))
            {
                return IconTemplate ?? ItemTemplate;
            }
            else if (string.Equals(name, "tg/collectibles", StringComparison.OrdinalIgnoreCase))
            {
                return IconTemplate ?? ItemTemplate;
            }
            else if (string.Equals(name, "tg/groupStickers", StringComparison.OrdinalIgnoreCase))
            {
                return GroupTemplate ?? ItemTemplate;
            }

            return ItemTemplate;
        }
    }
}
