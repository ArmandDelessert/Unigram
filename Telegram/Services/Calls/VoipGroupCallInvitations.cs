//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Td.Api;

namespace Telegram.Services.Calls
{
    /// <summary>
    /// The people invited to a call not bound to a chat who haven't joined it yet, in the order
    /// they were invited.
    /// </summary>
    /// <remarks>
    /// TDLib doesn't report them: an invitation is a message in the private chat with each of them,
    /// and only its edits tell whether the call is still ringing. Other participants' invitations
    /// are not known at all.
    /// </remarks>
    public partial class VoipGroupCallInvitations
    {
        // The server edits the message when the ringing ends; this is for an edit that never comes.
        private static readonly TimeSpan RingTimeout = TimeSpan.FromSeconds(90);

        // Nobody has to answer: their app joins by itself.
        private static readonly TimeSpan ExpectedTimeout = TimeSpan.FromSeconds(30);

        private readonly VoipGroupCall _call;

        // Guards the fields below and every entry. Reached from the UI thread, from TDLib's thread
        // and from the ring timers.
        private readonly object _lock = new();

        private readonly List<Entry> _entries = new();
        private bool _closed;

        public VoipGroupCallInvitations(VoipGroupCall call)
        {
            _call = call;
        }

        /// <summary>
        /// Raised on whichever thread made the change. Handlers marshal.
        /// </summary>
        public event EventHandler<VoipGroupCallInvitations, EventArgs> Changed;

        /// <summary>
        /// How many people are being called right now.
        /// </summary>
        public int CallingCount
        {
            get
            {
                lock (_lock)
                {
                    var count = 0;

                    foreach (var entry in _entries)
                    {
                        if (entry.IsCalling)
                        {
                            count++;
                        }
                    }

                    return count;
                }
            }
        }

        public bool IsCalling(long userId)
        {
            lock (_lock)
            {
                var index = IndexOf(userId);
                return index != -1 && _entries[index].IsCalling;
            }
        }

        public List<VoipGroupCallInvitation> GetInvitations()
        {
            lock (_lock)
            {
                var result = new List<VoipGroupCallInvitation>(_entries.Count);

                foreach (var entry in _entries)
                {
                    result.Add(new VoipGroupCallInvitation(entry.UserId)
                    {
                        IsCalling = entry.IsCalling,
                        IsExpected = entry.IsExpected
                    });
                }

                return result;
            }
        }

        /// <summary>
        /// Invites everyone at once, and completes when every request has been answered.
        /// </summary>
        public async Task<VoipGroupCallInviteResult> InviteAsync(IList<long> userIds, bool video)
        {
            var tasks = new List<Task<Td.Api.Object>>(userIds.Count);
            var invited = new List<long>(userIds.Count);

            foreach (var userId in userIds)
            {
                var entry = Add(userId);
                if (entry != null)
                {
                    invited.Add(userId);
                    tasks.Add(InviteAsync(entry, video));
                }
            }

            RaiseChanged();

            var responses = await Task.WhenAll(tasks);
            var result = new VoipGroupCallInviteResult();

            for (int i = 0; i < responses.Length; i++)
            {
                switch (responses[i])
                {
                    case InviteGroupCallParticipantResultSuccess:
                        break;
                    case InviteGroupCallParticipantResultUserPrivacyRestricted:
                        result.RestrictedUserIds.Add(invited[i]);
                        break;
                    case InviteGroupCallParticipantResultUserAlreadyParticipant:
                        result.AlreadyParticipantUserIds.Add(invited[i]);
                        break;
                    case InviteGroupCallParticipantResultUserWasBanned:
                        result.BannedUserIds.Add(invited[i]);
                        break;
                    case Error error:
                        result.Error ??= error;
                        break;
                }
            }

            return result;
        }

        /// <summary>
        /// Adds the other party of the private call this one replaces, who is sent here by the way
        /// that call ends. There is no invitation to act on, so they are only listed, until they
        /// join or it has taken too long.
        /// </summary>
        public void AddExpected(long userId)
        {
            var entry = Add(userId);
            if (entry == null)
            {
                return;
            }

            lock (_lock)
            {
                entry.IsExpected = true;

                if (entry.IsCalling && !_closed)
                {
                    entry.Timer = new Timer(OnExpectedTimeout, entry, ExpectedTimeout, Timeout.InfiniteTimeSpan);
                }
            }

            RaiseChanged();
        }

        private Entry Add(long userId)
        {
            lock (_lock)
            {
                if (_closed)
                {
                    return null;
                }

                var entry = new Entry(userId);
                var index = IndexOf(userId);

                if (index == -1)
                {
                    _entries.Add(entry);
                }
                else if (_entries[index].IsCalling)
                {
                    return null;
                }
                else
                {
                    // Called again after not answering: a new message, the same row.
                    _entries[index] = entry;
                }

                return entry;
            }
        }

        private Task<Td.Api.Object> InviteAsync(Entry entry, bool video)
        {
            var completion = new TaskCompletionSource<Td.Api.Object>(TaskCreationOptions.RunContinuationsAsynchronously);

            // Not SendAsync: the edit that ends the ringing arrives on the thread this is answered
            // on, so the message has to be known before the answer returns.
            _call.ClientService.Send(new InviteGroupCallParticipant(_call.Id, entry.UserId, video), result =>
            {
                OnInvited(entry, result);
                completion.TrySetResult(result);
            });

            return completion.Task;
        }

        private void OnInvited(Entry entry, Td.Api.Object result)
        {
            var stopped = false;
            var canceled = false;
            var changed = false;

            lock (_lock)
            {
                if (result is InviteGroupCallParticipantResultSuccess success)
                {
                    entry.ChatId = success.ChatId;
                    entry.MessageId = success.MessageId;

                    // Either of them was asked for while there was no message to act on.
                    stopped = entry.IsStopped;
                    canceled = entry.IsCanceled;

                    if (entry.IsCalling && !_closed)
                    {
                        entry.Timer = new Timer(OnRingTimeout, entry, RingTimeout, Timeout.InfiniteTimeSpan);
                    }
                }
                else
                {
                    entry.IsCalling = false;
                    changed = _entries.Remove(entry);
                }
            }

            if (canceled)
            {
                Revoke(entry.ChatId, entry.MessageId);
            }
            else if (stopped)
            {
                _call.ClientService.Send(new DeclineGroupCallInvitation(entry.ChatId, entry.MessageId));
            }

            if (changed)
            {
                RaiseChanged();
            }
        }

        /// <summary>
        /// Stops calling, and leaves the invitation for them to join later.
        /// </summary>
        public void StopCalling(long userId)
        {
            long chatId;
            long messageId;

            lock (_lock)
            {
                var index = IndexOf(userId);
                if (index == -1 || !_entries[index].IsCalling)
                {
                    return;
                }

                var entry = _entries[index];
                entry.IsStopped = true;
                entry.EndCalling();

                chatId = entry.ChatId;
                messageId = entry.MessageId;
            }

            // Without a message yet, OnInvited does it.
            if (messageId != 0)
            {
                _call.ClientService.Send(new DeclineGroupCallInvitation(chatId, messageId));
            }

            RaiseChanged();
        }

        /// <summary>
        /// Takes the invitation back, for both sides.
        /// </summary>
        public void Cancel(long userId)
        {
            long chatId;
            long messageId;

            lock (_lock)
            {
                var index = IndexOf(userId);
                if (index == -1)
                {
                    return;
                }

                var entry = _entries[index];
                entry.IsCanceled = true;
                entry.EndCalling();

                chatId = entry.ChatId;
                messageId = entry.MessageId;

                _entries.RemoveAt(index);
            }

            // Without a message yet, OnInvited does it.
            if (messageId != 0)
            {
                Revoke(chatId, messageId);
            }

            RaiseChanged();
        }

        private void Revoke(long chatId, long messageId)
        {
            // One after the other: the invitation can't be declined once its message is gone, and
            // it is what stops the ringing.
            _call.ClientService.Send(new DeclineGroupCallInvitation(chatId, messageId), result =>
            {
                _call.ClientService.Send(new DeleteMessages(chatId, new[] { messageId }, true));
            });
        }

        /// <summary>
        /// Forgets the invitation of someone who has joined.
        /// </summary>
        public void Remove(long userId)
        {
            lock (_lock)
            {
                var index = IndexOf(userId);
                if (index == -1)
                {
                    return;
                }

                _entries[index].EndCalling();
                _entries.RemoveAt(index);
            }

            RaiseChanged();
        }

        public void UpdateMessageContent(long chatId, long messageId, MessageGroupCall content)
        {
            if (!content.IsActive && !content.WasMissed)
            {
                return;
            }

            lock (_lock)
            {
                var index = IndexOf(chatId, messageId);
                if (index == -1 || !_entries[index].IsCalling)
                {
                    return;
                }

                _entries[index].EndCalling();
            }

            RaiseChanged();
        }

        public void UpdateDeleteMessages(long chatId, Vector<long> messageIds)
        {
            var changed = false;

            lock (_lock)
            {
                if (_entries.Count == 0)
                {
                    return;
                }

                foreach (var messageId in messageIds)
                {
                    var index = IndexOf(chatId, messageId);
                    if (index != -1)
                    {
                        _entries[index].EndCalling();
                        _entries.RemoveAt(index);
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                RaiseChanged();
            }
        }

        /// <summary>
        /// Called as the call ends. The invitations stay valid: a call outlives whoever leaves it.
        /// </summary>
        public void Close()
        {
            lock (_lock)
            {
                _closed = true;

                foreach (var entry in _entries)
                {
                    entry.EndCalling();
                }

                _entries.Clear();
            }
        }

        private void OnRingTimeout(object state)
        {
            lock (_lock)
            {
                var entry = (Entry)state;
                if (!entry.IsCalling)
                {
                    return;
                }

                entry.EndCalling();
            }

            RaiseChanged();
        }

        private void OnExpectedTimeout(object state)
        {
            lock (_lock)
            {
                var entry = (Entry)state;
                if (!entry.IsCalling)
                {
                    return;
                }

                entry.EndCalling();
                _entries.Remove(entry);
            }

            RaiseChanged();
        }

        private int IndexOf(long userId)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].UserId == userId)
                {
                    return i;
                }
            }

            return -1;
        }

        private int IndexOf(long chatId, long messageId)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].MessageId == messageId && _entries[i].ChatId == chatId)
                {
                    return i;
                }
            }

            return -1;
        }

        private void RaiseChanged()
        {
            Volatile.Read(ref Changed)?.Invoke(this, EventArgs.Empty);
        }

        private partial class Entry
        {
            public Entry(long userId)
            {
                UserId = userId;
            }

            public long UserId { get; }

            // 0 until the request is answered.
            public long ChatId { get; set; }
            public long MessageId { get; set; }

            public bool IsCalling { get; set; } = true;
            public bool IsExpected { get; set; }

            public bool IsStopped { get; set; }
            public bool IsCanceled { get; set; }

            public Timer Timer { get; set; }

            public void EndCalling()
            {
                IsCalling = false;

                Timer?.Dispose();
                Timer = null;
            }
        }
    }

    /// <summary>
    /// A copy, which belongs to whoever asked for it.
    /// </summary>
    public partial class VoipGroupCallInvitation
    {
        public VoipGroupCallInvitation(long userId)
        {
            UserId = userId;
        }

        public long UserId { get; }

        /// <summary>
        /// False once they declined, didn't answer, or the call was stopped: they can still join.
        /// </summary>
        public bool IsCalling { get; set; }

        /// <summary>
        /// True if they are coming from the private call this one replaces, with no invitation to
        /// stop or cancel.
        /// </summary>
        public bool IsExpected { get; set; }
    }

    /// <summary>
    /// Who couldn't be invited, by reason.
    /// </summary>
    public partial class VoipGroupCallInviteResult
    {
        public List<long> RestrictedUserIds { get; } = new();

        public List<long> AlreadyParticipantUserIds { get; } = new();

        public List<long> BannedUserIds { get; } = new();

        /// <summary>
        /// The first of the requests that failed for any other reason, or null.
        /// </summary>
        public Error Error { get; set; }
    }
}
