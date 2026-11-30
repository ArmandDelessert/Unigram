//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Telegram.Streams;
using Telegram.Td.Api;
using Telegram.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Telegram.Controls.Messages.Service
{
    public sealed partial class MessageGiveawayPrizeStarsContent : MessageService
    {
        public MessageGiveawayPrizeStarsContent()
        {
            DefaultStyleKey = typeof(MessageGiveawayPrizeStarsContent);
            Click += Service_Click;
        }

        #region InitializeComponent

        private AnimatedImage Animation;
        private TextBlock Title;

        protected override void OnApplyTemplate()
        {
            Animation = GetTemplateChild(nameof(Animation)) as AnimatedImage;
            Title = GetTemplateChild(nameof(Title)) as TextBlock;

            base.OnApplyTemplate();
        }

        #endregion

        protected override void UpdateContent(MessageViewModel message)
        {
            if (message.Content is not MessageGiveawayPrizeStars giveawayPrizeStars)
            {
                return;
            }

            Title.Text = Strings.ActionStarGiveawayPrizeTitle;
            Animation.Source = DelayedFileSource.FromSticker(message.ClientService, giveawayPrizeStars.Sticker);
        }

        public override void Recycle()
        {
            base.Recycle();

            if (IsTemplateApplied)
            {
                Animation.Source = null;
            }
        }

        private void Service_Click(object sender, RoutedEventArgs e)
        {
            if (Message?.Delegate != null)
            {
                Message.Delegate.ExecuteServiceMessage(Message);
            }
        }
    }
}
