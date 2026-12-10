// DX Voice Processor
// Copyright (c) 2026 Jürgen Häfele
// Licensed under the GPL-3.0 license
// See LICENSE file in the project root.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


namespace DXVoiceProcessor
{
    public class VoiceReference
    {
        public double RMS { get; set; } = 0.0;
        public double Peak { get; set; } = 0.0;
        public double SpeechThreshold { get; set; } = 0.0;
        public int SampleRate { get; set; } = 44100;
        public DateTime Created { get; set; } = DateTime.Now;
    }
}
