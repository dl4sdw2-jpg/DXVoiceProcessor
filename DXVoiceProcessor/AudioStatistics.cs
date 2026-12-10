using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DXVoiceProcessor
{
    public class AudioStatistics
    {
        public double RMS { get; set; } = 0.0;
        public double Peak { get; set; } = 0.0;
        public double CrestFactor { get; set; } = 0.0;
        public double DynamicRange { get; set; } = 0.0;
        public double NoiseFloor { get; set; } = 0.0;
        public double SpeechLevel { get; set; } = 0.0;
        public bool Clipping { get; set; } = false;
    }
}
