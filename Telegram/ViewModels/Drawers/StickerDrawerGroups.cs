//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using System.Collections.Generic;
using Telegram.Collections;
using Telegram.Services;
using Telegram.Td.Api;

namespace Telegram.ViewModels.Drawers
{
    /// <summary>
    /// A section of the sticker drawer under a header described by a <see cref="StickerSetInfo"/>:
    /// an installed set, or a list such as the favourites.
    /// </summary>
    public abstract partial class StickerGroup : CachedItemsGroup<StickerViewModel>, IDrawerGroup
    {
        protected readonly IClientService _clientService;
        protected StickerSetInfo _info;

        protected StickerGroup(IClientService clientService, StickerSetInfo info, int count)
            : base(count)
        {
            _clientService = clientService;
            _info = info;
        }

        public long Id => _info.Id;

        public string Name => _info.Name;

        public string Title => _info.Title;

        public bool IsInstalled => _info.IsInstalled;

        public Thumbnail Thumbnail => _info.Thumbnail;

        // Made again when the list comes back, which a scroll past every set would otherwise keep.
        protected override void OnUntracked()
        {
            ReleaseItems();
        }

        public override string ToString()
        {
            return Title ?? base.ToString();
        }

        public static implicit operator StickerSetInfo(StickerGroup group)
        {
            return group._info;
        }
    }

    /// <summary>
    /// A sticker set that is read when the list first reaches it. Until then its slots are
    /// placeholders, as many as the set's info says it has.
    /// </summary>
    public sealed partial class StickerSetGroup : StickerGroup
    {
        // How long a set whose request failed waits before the next range change asks again.
        private const int RetryDelay = 3000;

        private StickerSet _set;

        private bool _loading;
        private bool _detached;

        private bool _failed;
        private int _failedAt;

        public StickerSetGroup(IClientService clientService, StickerSetInfo info)
            : base(clientService, info, info.Size)
        {
        }

        public StickerSetGroup(IClientService clientService, StickerSetInfo info, StickerSet set)
            : base(clientService, info, set.Stickers.Count)
        {
            _set = set;
        }

        public bool IsLoaded => _set != null;

        /// <summary>
        /// Takes the info a newer list of installed sets came with. A set whose size has changed is
        /// read again when the list next reaches it.
        /// </summary>
        public void Update(StickerSetInfo info)
        {
            _info = info;

            if (info.Size != Count)
            {
                _set = null;
                _failed = false;
                Reset(info.Size);
            }
        }

        protected override StickerViewModel CreateItem(int index)
        {
            if (_set != null)
            {
                return new StickerViewModel(_clientService, _set.Stickers[index]);
            }

            return new StickerViewModel(_clientService, _info.Id);
        }

        protected override void OnTracked()
        {
            if (_set != null || _loading || _detached)
            {
                return;
            }

            if (_failed && unchecked(Environment.TickCount - _failedAt) < RetryDelay)
            {
                return;
            }

            _loading = true;
            Load();
        }

        // GetStickerSet answers from TDLib's copy after the first request, so the set is read again
        // rather than kept.
        protected override void OnUntracked()
        {
            _set = null;
            ReleaseItems();
        }

        protected override void OnDetached()
        {
            _detached = true;
        }

        // Started while the view walks its groups. SendAsync runs its continuation asynchronously, so
        // the view is never changed before the walk is done.
        private async void Load()
        {
            var response = await _clientService.SendAsync(new GetStickerSet(_info.Id));

            _loading = false;

            if (_detached || !IsInRange)
            {
                return;
            }

            if (response is StickerSet set)
            {
                _set = set;
                _failed = false;

                if (set.Stickers.Count == Count)
                {
                    NotifyItemsChanged();
                }
                else
                {
                    Reset(set.Stickers.Count);
                }
            }
            else
            {
                _failed = true;
                _failedAt = Environment.TickCount;
            }
        }
    }

    /// <summary>
    /// A list of stickers already in hand, such as the favourites or the recents.
    /// </summary>
    public partial class StickerListGroup : StickerGroup
    {
        private IReadOnlyList<Sticker> _stickers = Array.Empty<Sticker>();

        public StickerListGroup(IClientService clientService, StickerSetInfo info)
            : base(clientService, info, 0)
        {
        }

        public IReadOnlyList<Sticker> Stickers => _stickers;

        public void Update(IReadOnlyList<Sticker> stickers)
        {
            _stickers = stickers;
            Reset(stickers.Count);
        }

        protected override StickerViewModel CreateItem(int index)
        {
            return new StickerViewModel(_clientService, _stickers[index]);
        }
    }

    /// <summary>
    /// Stickers a search found, which later pages are added to at the end.
    /// </summary>
    public sealed partial class StickerResultsGroup : StickerGroup
    {
        private readonly List<Sticker> _stickers;

        public StickerResultsGroup(IClientService clientService, StickerSetInfo info, List<Sticker> stickers)
            : base(clientService, info, stickers.Count)
        {
            _stickers = stickers;
        }

        public void Add(List<Sticker> stickers)
        {
            _stickers.AddRange(stickers);
            Append(_stickers.Count);
        }

        protected override StickerViewModel CreateItem(int index)
        {
            return new StickerViewModel(_clientService, _stickers[index]);
        }
    }

    /// <summary>
    /// The sticker set a supergroup has chosen, shown with the chat's photo on the toolbar.
    /// </summary>
    public sealed partial class SupergroupStickerGroup : StickerListGroup
    {
        public SupergroupStickerGroup(IClientService clientService, StickerSetInfo info)
            : base(clientService, info)
        {
        }

        public long ChatId { get; set; }
    }
}
