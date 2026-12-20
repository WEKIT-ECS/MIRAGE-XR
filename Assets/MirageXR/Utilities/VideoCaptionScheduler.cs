using System;
using System.Collections.Generic;
using System.Text;

namespace MirageXR
{
    /// <summary>
    /// Splits plain-text video captions into readable chunks and maps playback timestamps
    /// to the active chunk index and display duration for <see cref="CaptionManager"/>.
    /// </summary>
    public sealed class VideoCaptionScheduler
    {
        public readonly struct Cue
        {
            public readonly string Text;
            public readonly float StartSeconds;
            public readonly float DurationSeconds;

            public Cue(string text, float startSeconds, float durationSeconds)
            {
                Text = text;
                StartSeconds = startSeconds;
                DurationSeconds = durationSeconds;
            }
        }

        private readonly List<Cue> _cues = new();

        public IReadOnlyList<Cue> Cues => _cues;

        public VideoCaptionScheduler(string plainText, double totalDurationSeconds, int maxCharsPerChunk = 90)
        {
            var chunks = SplitIntoChunks(plainText, Math.Max(20, maxCharsPerChunk));
            if (chunks.Count == 0)
            {
                return;
            }

            const float fallbackChunkSeconds = 4.0f;
            var totalDuration = totalDurationSeconds > 0.1
                ? (float)totalDurationSeconds
                : chunks.Count * fallbackChunkSeconds;

            var totalChars = 0;
            foreach (var c in chunks)
            {
                totalChars += Math.Max(1, c.Length);
            }

            var cursor = 0f;
            for (var i = 0; i < chunks.Count; i++)
            {
                var weight = Math.Max(1, chunks[i].Length) / (float)totalChars;
                var duration = i == chunks.Count - 1
                    ? Math.Max(1.0f, totalDuration - cursor)
                    : Math.Max(1.0f, totalDuration * weight);

                _cues.Add(new Cue(chunks[i], cursor, duration));
                cursor += duration;
            }
        }

        public int GetCueIndexAtTime(double playbackSeconds)
        {
            if (_cues.Count == 0 || playbackSeconds < 0)
            {
                return -1;
            }

            for (var i = _cues.Count - 1; i >= 0; i--)
            {
                if (playbackSeconds >= _cues[i].StartSeconds)
                {
                    return i;
                }
            }

            return 0;
        }

        public static List<string> SplitIntoChunks(string text, int maxCharsPerChunk = 90)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(text))
            {
                return result;
            }

            var normalized = string.Join(" ", text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (normalized.Length <= maxCharsPerChunk)
            {
                result.Add(normalized);
                return result;
            }

            var sentences = SplitSentences(normalized);
            var current = new StringBuilder();

            foreach (var sentence in sentences)
            {
                if (sentence.Length > maxCharsPerChunk)
                {
                    if (current.Length > 0)
                    {
                        result.Add(current.ToString().Trim());
                        current.Clear();
                    }
                    result.AddRange(WrapByWords(sentence, maxCharsPerChunk));
                    continue;
                }

                if (current.Length > 0 && current.Length + 1 + sentence.Length > maxCharsPerChunk)
                {
                    result.Add(current.ToString().Trim());
                    current.Clear();
                }

                if (current.Length > 0)
                {
                    current.Append(' ');
                }
                current.Append(sentence);
            }

            if (current.Length > 0)
            {
                result.Add(current.ToString().Trim());
            }

            return result;
        }

        private static List<string> SplitSentences(string text)
        {
            var list = new List<string>();
            var start = 0;

            for (var i = 0; i < text.Length; i++)
            {
                var ch = text[i];
                if (ch == '.' || ch == '!' || ch == '?')
                {
                    var nextIsSpaceOrEnd = i == text.Length - 1 || char.IsWhiteSpace(text[i + 1]);
                    if (nextIsSpaceOrEnd)
                    {
                        var segment = text.Substring(start, i - start + 1).Trim();
                        if (!string.IsNullOrEmpty(segment))
                        {
                            list.Add(segment);
                        }
                        start = i + 1;
                    }
                }
            }

            if (start < text.Length)
            {
                var tail = text.Substring(start).Trim();
                if (!string.IsNullOrEmpty(tail))
                {
                    list.Add(tail);
                }
            }

            return list;
        }

        private static List<string> WrapByWords(string text, int maxChars)
        {
            var list = new List<string>();
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var current = new StringBuilder();

            foreach (var word in words)
            {
                if (current.Length > 0 && current.Length + 1 + word.Length > maxChars)
                {
                    list.Add(current.ToString());
                    current.Clear();
                }

                if (current.Length > 0)
                {
                    current.Append(' ');
                }
                current.Append(word);
            }

            if (current.Length > 0)
            {
                list.Add(current.ToString());
            }

            return list;
        }
    }
}
