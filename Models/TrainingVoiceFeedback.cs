using System.Buffers.Binary;

namespace SpeakUp.Models;

public sealed record TrainingVoiceFeedback(bool Required, bool Ready, int? WordsPerMinute, decimal? LongestPauseSeconds,
    decimal? DurationSeconds)
{
    // Metrics come from the uploaded PCM, never from client-supplied grades or a typed transcript.
    public static TrainingVoiceFeedback Measure(ReadOnlySpan<byte> wave, string transcript, bool required)
    {
        if (wave.Length < 44 || !wave[..4].SequenceEqual("RIFF"u8) || !wave[8..12].SequenceEqual("WAVE"u8) ||
            BinaryPrimitives.ReadInt32LittleEndian(wave[24..]) != 16000 ||
            BinaryPrimitives.ReadInt16LittleEndian(wave[22..]) != 1 || BinaryPrimitives.ReadInt16LittleEndian(wave[34..]) != 16)
            return new(required, false, null, null, null);
        var count = (wave.Length - 44) / 640; // 20 ms frames, mono 16-bit at 16 kHz.
        var voiced = new bool[count];
        for (var frame = 0; frame < count; frame++)
        {
            double energy = 0;
            for (var index = 0; index < 320; index++)
            {
                var sample = BinaryPrimitives.ReadInt16LittleEndian(wave[(44 + frame * 640 + index * 2)..]) / 32768d;
                energy += sample * sample;
            }
            voiced[frame] = Math.Sqrt(energy / 320) > .008;
        }
        var first = Array.FindIndex(voiced, value => value);
        var last = Array.FindLastIndex(voiced, value => value);
        if (first < 0) return new(required, false, null, null, count * .02m);
        var longest = 0;
        var gap = 0;
        for (var frame = first; frame <= last; frame++)
        {
            gap = voiced[frame] ? 0 : gap + 1;
            longest = Math.Max(longest, gap);
        }
        var seconds = (last - first + 1) * .02m;
        var words = AnswerDelivery.WordCount(transcript);
        var pace = seconds > 0 ? (int)Math.Round(words * 60m / seconds) : 0;
        return new(required, seconds >= 10 && voiced.Count(value => value) >= 150 && words >= 15 && pace is >= 75 and <= 210 && longest <= 150,
            pace, longest * .02m, seconds);
    }
}
