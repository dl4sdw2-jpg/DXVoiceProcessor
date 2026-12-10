// DX Voice Processor
// Copyright (c) 2026 Jürgen Häfele
// Licensed under the GPL-3.0 license
// See LICENSE file in the project root.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NAudio.Dsp;

namespace DXVoiceProcessor
{
    
    public class EqBandProcessor
    {
        private int sampleRate;
        private float freq;
        private float gainSmooth;
        private float attackCoeff;
        private float releaseCoeff;

        public BiQuadFilter Filter { get; private set; }
        public float GainDb { get; private set; }
        public float GainReductionDb
        {
            get { return Math.Max(0f, -20f * (float)Math.Log10(Math.Max(gainSmooth, 1e-6f))); }
        }
        public float ThresholdDb { get; private set; }
        public float Ratio { get; private set; }
        public int AttackMs { get; private set; }
        public int ReleaseMs { get; private set; }
        internal float Frequency { get { return freq; } }

        public EqBandProcessor(int sampleRate, float freq, float gainDb, float thresholdDb, float ratio, int attackMs, int releaseMs)
        {
            this.sampleRate = sampleRate;
            this.freq = freq;
            gainSmooth = 1.0f;

            UpdateParameters(gainDb, thresholdDb, ratio, attackMs, releaseMs);
        }

        private void UpdateCoefficients()
        {
            attackCoeff = (float)Math.Exp(-1.0 / (AttackMs * 0.001 * sampleRate));
            releaseCoeff = (float)Math.Exp(-1.0 / (ReleaseMs * 0.001 * sampleRate));
        }

        // Öffentliche Methode zum Aktualisieren
        public void UpdateParameters(float gainDb, float thresholdDb, float ratio, int attackMs, int releaseMs)
        {
            GainDb = gainDb;
            ThresholdDb = thresholdDb;
            Ratio = ratio;
            AttackMs = attackMs;
            ReleaseMs = releaseMs;

            Filter = BiQuadFilter.PeakingEQ(sampleRate, freq, 0.7f, gainDb);
            UpdateCoefficients();
        }

        public float Process(float sample)
        {
            return ProcessCompression(ProcessFilter(sample));
        }

        internal float ProcessFilter(float sample)
        {
            return Filter.Transform(sample);
        }

        internal float ProcessCompression(float sample)
        {
            float db = 20f * (float)Math.Log10(Math.Abs(sample) + 1e-6f);
            float desiredGain = 1.0f;

            if (db > ThresholdDb)
            {
                float gainReduction = (db - ThresholdDb) * (1f - 1f / Ratio);
                float newDb = db - gainReduction;
                float newSample = (float)Math.Pow(10, newDb / 20f);
                desiredGain = newSample / (Math.Abs(sample) + 1e-6f);
            }

            if (desiredGain < gainSmooth)
                gainSmooth = desiredGain + attackCoeff * (gainSmooth - desiredGain);
            else
                gainSmooth = desiredGain + releaseCoeff * (gainSmooth - desiredGain);

            return sample * gainSmooth;
        }
    }

    internal sealed class EqProcessingChain
    {
        private const int MeterUpdateIntervalSamples = 480;
        private readonly EqBandProcessor[] bands;
        private readonly int[] gainReductionTenthsDb;
        private int samplesUntilMeterUpdate;

        public EqProcessingChain(EqBandProcessor[] bands)
        {
            if (bands == null || bands.Length != 12)
                throw new ArgumentException("A 12-band EQ chain is required.", "bands");

            this.bands = bands;
            gainReductionTenthsDb = new int[bands.Length];
        }

        public float Process(float sample)
        {
            for (int i = 0; i < bands.Length; i++)
                sample = bands[i].Process(sample);

            if (++samplesUntilMeterUpdate >= MeterUpdateIntervalSamples)
            {
                for (int i = 0; i < bands.Length; i++)
                {
                    int reduction = (int)Math.Round(bands[i].GainReductionDb * 10f);
                    System.Threading.Interlocked.Exchange(ref gainReductionTenthsDb[i], reduction);
                }

                samplesUntilMeterUpdate = 0;
            }

            return sample;
        }

        public void CopyGainReductionTo(float[] destination)
        {
            if (destination == null || destination.Length < bands.Length)
                throw new ArgumentException("The destination must contain one entry per EQ band.", "destination");

            for (int i = 0; i < bands.Length; i++)
                destination[i] = System.Threading.Interlocked.CompareExchange(ref gainReductionTenthsDb[i], 0, 0) / 10f;
        }
    }

}
