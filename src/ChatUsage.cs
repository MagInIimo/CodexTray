using System;
using System.Collections.Generic;

namespace CodexTray
{
    // An observed, already-normalized positive token delta, not a cumulative total.
    public sealed class ChatUsageSample
    {
        public string ThreadId { get; set; }
        public string EventId { get; set; }
        public long UtcEpoch { get; set; }
        public long Tokens { get; set; }
    }

    public sealed class ChatUsageRow
    {
        public string ThreadId { get; set; }
        public string Title { get; set; }
        public string Project { get; set; }
        public long Tokens { get; set; }
        public double SharePct { get; set; }
    }

    public static class ChatUsage
    {
        private sealed class Bucket
        {
            public decimal Tokens;
            public Dictionary<string, ChatUsageSample> Events =
                new Dictionary<string, ChatUsageSample>(StringComparer.Ordinal);
            public HashSet<string> Conflicts = new HashSet<string>(StringComparer.Ordinal);
        }

        public static List<ChatUsageRow> Calculate(IEnumerable<ChatUsageSample> samples,
            long startEpoch, long endEpoch, IEnumerable<ThreadInfo> threads)
        {
            bool ignored;
            return Calculate(samples, startEpoch, endEpoch, threads, out ignored);
        }

        // "Incomplete" here means malformed or contradictory supplied samples were excluded,
        // or a displayed count saturated. The parser must independently flag missing logs,
        // partial history, and unobserved usage; this helper cannot infer account coverage.
        public static List<ChatUsageRow> Calculate(IEnumerable<ChatUsageSample> samples,
            long startEpoch, long endEpoch, IEnumerable<ThreadInfo> threads, out bool incomplete)
        {
            incomplete = false;
            var rows = new List<ChatUsageRow>();
            if (samples == null || startEpoch >= endEpoch)
            {
                incomplete = true;
                return rows;
            }

            var metadata = new Dictionary<string, ThreadInfo>(StringComparer.Ordinal);
            if (threads != null)
                foreach (ThreadInfo ti in threads)
                    if (ti != null && !string.IsNullOrWhiteSpace(ti.Id) && !metadata.ContainsKey(ti.Id))
                        metadata.Add(ti.Id, ti);

            var buckets = new Dictionary<string, Bucket>(StringComparer.Ordinal);
            foreach (ChatUsageSample sample in samples)
            {
                if (sample == null)
                {
                    incomplete = true;
                    continue;
                }
                if (sample.UtcEpoch < startEpoch || sample.UtcEpoch >= endEpoch) continue;
                if (sample.Tokens < 0 || string.IsNullOrWhiteSpace(sample.ThreadId))
                {
                    incomplete = true;
                    continue;
                }
                if (sample.Tokens == 0) continue;
                Bucket bucket;
                if (!buckets.TryGetValue(sample.ThreadId, out bucket))
                {
                    bucket = new Bucket();
                    buckets.Add(sample.ThreadId, bucket);
                }
                if (!string.IsNullOrWhiteSpace(sample.EventId))
                {
                    if (bucket.Conflicts.Contains(sample.EventId)) continue;
                    ChatUsageSample previous;
                    if (bucket.Events.TryGetValue(sample.EventId, out previous))
                    {
                        if (previous.Tokens != sample.Tokens || previous.UtcEpoch != sample.UtcEpoch)
                        {
                            // Contradictory records for one strong identity are not safe to count.
                            incomplete = true;
                            bucket.Conflicts.Add(sample.EventId);
                            bucket.Events.Remove(sample.EventId);
                            bucket.Tokens -= previous.Tokens;
                        }
                        continue;
                    }
                    // Snapshot fields in case an input iterator reuses a single mutable object.
                    bucket.Events.Add(sample.EventId, new ChatUsageSample
                    {
                        Tokens = sample.Tokens, UtcEpoch = sample.UtcEpoch
                    });
                }
                bucket.Tokens += sample.Tokens;
            }

            decimal total = 0;
            foreach (Bucket bucket in buckets.Values) total += bucket.Tokens;
            if (total <= 0) return rows;

            var ordered = new List<KeyValuePair<string, Bucket>>(buckets);
            ordered.Sort(delegate(KeyValuePair<string, Bucket> a, KeyValuePair<string, Bucket> b)
            {
                int compared = b.Value.Tokens.CompareTo(a.Value.Tokens);
                return compared != 0 ? compared : string.CompareOrdinal(a.Key, b.Key);
            });
            foreach (KeyValuePair<string, Bucket> item in ordered)
            {
                decimal amount = item.Value.Tokens;
                if (amount <= 0) continue;
                ThreadInfo ti;
                metadata.TryGetValue(item.Key, out ti);
                if (amount > long.MaxValue) incomplete = true;
                rows.Add(new ChatUsageRow
                {
                    ThreadId = item.Key,
                    Title = ti != null && !string.IsNullOrWhiteSpace(ti.Title) ? ti.Title : item.Key,
                    Project = ti != null ? (ti.Project ?? "") : "",
                    Tokens = amount > long.MaxValue ? long.MaxValue : (long)amount,
                    // Divide first, so even extremely large totals cannot overflow when multiplied.
                    SharePct = (double)(amount / total * 100m)
                });
            }
            return rows;
        }
    }
}