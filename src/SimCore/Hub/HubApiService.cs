using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Hub
{
    /// <summary>
    /// Non-blocking Hub API bridge combining pre-flight anti-cheat validation,
    /// canonical idempotency keys (bk:run:{runId}:{userId}), and a bounded
    /// offline retry queue so network drops never interrupt or crash gameplay.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class HubApiService
    {
        public const int MaxQueuedRuns = 32;
        public const int MaxQueuedStatsSyncs = 16;

        private readonly IHubApiTransport _transport;
        private readonly Queue<QueuedRun> _runRetryQueue = new Queue<QueuedRun>();
        private readonly Queue<HubStatsSyncPayload> _statsRetryQueue = new Queue<HubStatsSyncPayload>();

        private readonly struct QueuedRun
        {
            public HubRunSubmission Submission { get; }
            public int? CeilingUsd { get; }

            public QueuedRun(HubRunSubmission submission, int? ceilingUsd)
            {
                Submission = submission;
                CeilingUsd = ceilingUsd;
            }
        }

        public bool IsLiveTransport => _transport != null && _transport.IsLive;
        public int QueuedRunCount => _runRetryQueue.Count;
        public int QueuedStatsCount => _statsRetryQueue.Count;
        public int TotalQueuedCount => _runRetryQueue.Count + _statsRetryQueue.Count;
        public int SubmittedCount { get; private set; }
        public int RejectedCount { get; private set; }
        public string LastRejectionReason { get; private set; } = string.Empty;
        public string LastIdempotencyKey { get; private set; } = string.Empty;

        public HubApiService(IHubApiTransport transport)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        }

        public HubSubmitResult SubmitRun(HubRunSubmission submission, int? maxRoomDamageCeilingUsd = null)
        {
            if (!HubSubmissionValidator.ValidateRun(submission, maxRoomDamageCeilingUsd, out string reason))
            {
                RejectedCount++;
                LastRejectionReason = reason;
                return HubSubmitResult.Rejected(reason);
            }

            LastIdempotencyKey = submission.IdempotencyKey;

            HubSubmitResult res;
            try
            {
                res = _transport.SubmitTrialRun(submission);
            }
            catch (Exception)
            {
                res = HubSubmitResult.TransientError("TRANSPORT_EXCEPTION");
            }

            if (res.Success)
            {
                SubmittedCount++;
                return res;
            }

            if (res.IsTransientFailure)
            {
                EnqueueRun(submission, maxRoomDamageCeilingUsd);
                return HubSubmitResult.Queued(submission.RunId, res.RejectedReason);
            }

            RejectedCount++;
            LastRejectionReason = res.RejectedReason;
            return res;
        }

        public HubSubmitResult SyncStats(HubStatsSyncPayload payload)
        {
            if (!HubSubmissionValidator.ValidateStatsSync(payload, out string reason))
            {
                RejectedCount++;
                LastRejectionReason = reason;
                return HubSubmitResult.Rejected(reason);
            }

            HubSubmitResult res;
            try
            {
                res = _transport.SyncPlayerStats(payload);
            }
            catch (Exception)
            {
                res = HubSubmitResult.TransientError("TRANSPORT_EXCEPTION");
            }

            if (res.Success)
            {
                SubmittedCount++;
                return res;
            }

            if (res.IsTransientFailure)
            {
                EnqueueStats(payload);
                return HubSubmitResult.Queued(payload.UserId, res.RejectedReason);
            }

            RejectedCount++;
            LastRejectionReason = res.RejectedReason;
            return res;
        }

        public int FlushRetryQueue(int maxItems = 10)
        {
            int limit = maxItems < 1 ? 1 : maxItems;
            int flushed = 0;

            while (flushed < limit && _runRetryQueue.Count > 0)
            {
                var item = _runRetryQueue.Peek();
                if (!HubSubmissionValidator.ValidateRun(item.Submission, item.CeilingUsd, out _))
                {
                    _runRetryQueue.Dequeue();
                    RejectedCount++;
                    continue;
                }

                HubSubmitResult res;
                try
                {
                    res = _transport.SubmitTrialRun(item.Submission);
                }
                catch (Exception)
                {
                    break; // Keep remaining items queued until connectivity returns.
                }

                if (res.Success)
                {
                    _runRetryQueue.Dequeue();
                    SubmittedCount++;
                    flushed++;
                }
                else if (res.IsTransientFailure)
                {
                    break;
                }
                else
                {
                    _runRetryQueue.Dequeue();
                    RejectedCount++;
                    LastRejectionReason = res.RejectedReason;
                }
            }

            while (flushed < limit && _statsRetryQueue.Count > 0)
            {
                var item = _statsRetryQueue.Peek();
                if (!HubSubmissionValidator.ValidateStatsSync(item, out _))
                {
                    _statsRetryQueue.Dequeue();
                    RejectedCount++;
                    continue;
                }

                HubSubmitResult res;
                try
                {
                    res = _transport.SyncPlayerStats(item);
                }
                catch (Exception)
                {
                    break;
                }

                if (res.Success)
                {
                    _statsRetryQueue.Dequeue();
                    SubmittedCount++;
                    flushed++;
                }
                else if (res.IsTransientFailure)
                {
                    break;
                }
                else
                {
                    _statsRetryQueue.Dequeue();
                    RejectedCount++;
                    LastRejectionReason = res.RejectedReason;
                }
            }

            return flushed;
        }

        private void EnqueueRun(HubRunSubmission submission, int? ceilingUsd)
        {
            while (_runRetryQueue.Count >= MaxQueuedRuns)
            {
                _runRetryQueue.Dequeue();
            }
            _runRetryQueue.Enqueue(new QueuedRun(submission, ceilingUsd));
        }

        private void EnqueueStats(HubStatsSyncPayload payload)
        {
            while (_statsRetryQueue.Count >= MaxQueuedStatsSyncs)
            {
                _statsRetryQueue.Dequeue();
            }
            _statsRetryQueue.Enqueue(payload);
        }
    }
}
