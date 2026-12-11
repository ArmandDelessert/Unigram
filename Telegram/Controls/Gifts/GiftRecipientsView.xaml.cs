//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System.Collections.Generic;
using Telegram.Controls.Cells;
using Telegram.Services;
using Telegram.Td.Api;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Telegram.Controls.Gifts
{
    /// <summary>
    /// The likeliest people to send a gift to, above the list of chats.
    /// </summary>
    public sealed partial class GiftRecipientsView : UserControl
    {
        private readonly IClientService _clientService;

        private readonly IList<Chat> _birthdays;
        private readonly IList<Chat> _frequent;

        public GiftRecipientsView(IClientService clientService, IList<Chat> birthdays, IList<Chat> frequent)
        {
            _clientService = clientService;
            _birthdays = birthdays;
            _frequent = frequent;

            InitializeComponent();

            BirthdaysTitle.Visibility = BirthdaysList.Visibility = birthdays.Count > 0
                ? Visibility.Visible
                : Visibility.Collapsed;

            FrequentTitle.Visibility = FrequentList.Visibility = frequent.Count > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        public event ItemClickEventHandler ItemClick;

        private void OnItemClick(object sender, ItemClickEventArgs e)
        {
            ItemClick?.Invoke(sender, e);
        }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }
            else if (args.ItemContainer.ContentTemplateRoot is ChatShareCell chatCell)
            {
                chatCell.UpdateChat(_clientService, args, OnContainerContentChanging);
            }
        }
    }
}
