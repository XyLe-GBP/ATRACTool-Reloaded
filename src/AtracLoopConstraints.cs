namespace ATRACTool_Reloaded
{
    internal enum AtracLoopEncoder
    {
        Atrac3,
        Atrac9Psv,
        Atrac9Ps4,
    }

    internal readonly record struct AtracLoopValidationResult(
        bool IsValid,
        string ErrorMessage,
        long MinimumLoopLength);

    internal static class AtracLoopConstraints
    {
        public static AtracLoopValidationResult Validate(
            AtracLoopEncoder encoder,
            long loopStart,
            long loopEnd,
            long totalSamples,
            int inputSampleRate,
            int atrac9OutputSampleRate = 48000)
        {
            if (totalSamples <= 0)
                return Invalid("The input audio has no samples.");

            if (loopStart < 0)
                return Invalid("LoopStart must be greater than or equal to zero.");

            if (loopEnd <= loopStart)
                return Invalid("LoopEnd must be greater than LoopStart.");

            if (loopEnd >= totalSamples)
                return Invalid($"LoopEnd must be less than the total sample count ({totalSamples}).");

            long minimumLoopLength = GetMinimumLoopLength(
                encoder,
                inputSampleRate,
                atrac9OutputSampleRate);
            long loopLength = loopEnd - loopStart;
            if (loopLength < minimumLoopLength)
            {
                return Invalid(
                    $"The interval between LoopStart and LoopEnd must be at least {minimumLoopLength} samples for the selected encoder.",
                    minimumLoopLength);
            }

            return new AtracLoopValidationResult(true, string.Empty, minimumLoopLength);
        }

        public static long ScaleSample(long sample, int sourceSampleRate, int targetSampleRate)
        {
            if (sample < 0 || sourceSampleRate <= 0 || targetSampleRate <= 0)
                return -1;

            decimal scaled = ((decimal)sample * targetSampleRate + sourceSampleRate / 2M) / sourceSampleRate;
            return scaled > long.MaxValue ? -1 : decimal.ToInt64(decimal.Floor(scaled));
        }

        private static long GetMinimumLoopLength(
            AtracLoopEncoder encoder,
            int inputSampleRate,
            int atrac9OutputSampleRate)
        {
            return encoder switch
            {
                AtracLoopEncoder.Atrac3 => 6143,
                AtracLoopEncoder.Atrac9Ps4 => 1,
                AtracLoopEncoder.Atrac9Psv when atrac9OutputSampleRate is 12000 or 24000 => 3071,
                AtracLoopEncoder.Atrac9Psv => GetPsvAtrac9MinimumLoopLength(inputSampleRate),
                _ => 1,
            };
        }

        private static long GetPsvAtrac9MinimumLoopLength(int inputSampleRate)
        {
            // PSV at9tool uses a 64 ms analysis span and requires the end point
            // to be at least one sample before the next span boundary.
            if (inputSampleRate <= 0)
                return 3071;

            return Math.Max(1, inputSampleRate * 64L / 1000L - 1L);
        }

        private static AtracLoopValidationResult Invalid(string message, long minimumLoopLength = 0)
        {
            return new AtracLoopValidationResult(false, message, minimumLoopLength);
        }
    }
}
