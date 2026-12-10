// DX Voice Processor
// Copyright (c) 2026 Jürgen Häfele
// Licensed under the GPL-3.0 license
// See LICENSE file in the project root.

using System;
using System.IO;
using System.IO.Ports;
using System.Net.Sockets;
using System.Text;

namespace DXVoiceProcessor
{
    internal sealed class PttController : IDisposable
    {
        private readonly object syncRoot = new object();
        private string activeMode;
        private string activeHost;
        private int activePort;
        private string activeSerialLine;
        private SerialPort serialPort;

        public void Activate(UserPreferences preferences)
        {
            lock (syncRoot)
            {
                if (preferences == null)
                    throw new ArgumentNullException("preferences");
                if (activeMode != null)
                    throw new InvalidOperationException(VoiceLocalization.Translate("PTT is already active."));

                if (preferences.PttMode == "rigctl")
                {
                    if (string.IsNullOrWhiteSpace(preferences.RigctlHost))
                        throw new InvalidOperationException(VoiceLocalization.Translate(
                            "Enter a rigctl server address."));
                    if (preferences.RigctlPort < 1 || preferences.RigctlPort > 65535)
                        throw new InvalidOperationException(VoiceLocalization.Translate(
                            "The rigctl server port must be between 1 and 65535."));
                }
                else if (preferences.PttMode == "serial" &&
                    string.IsNullOrWhiteSpace(preferences.SerialPortName))
                    throw new InvalidOperationException(VoiceLocalization.Translate(
                        "Select a serial COM port for PTT control."));

                activeMode = preferences.PttMode;
                if (activeMode == "rigctl")
                {
                    activeHost = preferences.RigctlHost;
                    activePort = preferences.RigctlPort;
                    SendRigctl(true);
                }
                else if (activeMode == "serial")
                {
                    activeSerialLine = preferences.SerialLine;
                    serialPort = new SerialPort(preferences.SerialPortName)
                    {
                        Handshake = Handshake.None,
                        RtsEnable = false,
                        DtrEnable = false
                    };
                    serialPort.Open();
                    SetSerialLine(true);
                }
                else if (activeMode != "vox")
                    throw new InvalidOperationException(VoiceLocalization.Translate(
                        "The selected PTT control mode is not supported."));
            }
        }

        public void Deactivate()
        {
            lock (syncRoot)
            {
                if (activeMode == null)
                    return;

                if (activeMode == "rigctl")
                {
                    SendRigctl(false);
                    activeMode = null;
                    activeHost = null;
                    activePort = 0;
                }
                else if (activeMode == "serial")
                {
                    try
                    {
                        if (serialPort != null && serialPort.IsOpen)
                            SetSerialLine(false);
                    }
                    finally
                    {
                        if (serialPort != null)
                        {
                            serialPort.Dispose();
                            serialPort = null;
                        }
                        activeMode = null;
                        activeSerialLine = null;
                    }
                }
                else
                    activeMode = null;
            }
        }

        private void SetSerialLine(bool enabled)
        {
            if (activeSerialLine == "DTR")
                serialPort.DtrEnable = enabled;
            else
                serialPort.RtsEnable = enabled;
        }

        private void SendRigctl(bool enabled)
        {
            if (string.IsNullOrWhiteSpace(activeHost))
                throw new InvalidOperationException(VoiceLocalization.Translate(
                    "Enter a rigctl server address."));
            if (activePort < 1 || activePort > 65535)
                throw new InvalidOperationException(VoiceLocalization.Translate(
                    "The rigctl server port must be between 1 and 65535."));

            using (var client = new TcpClient())
            {
                IAsyncResult connect = client.BeginConnect(activeHost, activePort, null, null);
                try
                {
                    if (!connect.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(2)))
                        throw new TimeoutException(VoiceLocalization.Translate(
                            "Timed out connecting to the rigctl server."));
                    client.EndConnect(connect);
                }
                finally
                {
                    connect.AsyncWaitHandle.Close();
                }

                client.ReceiveTimeout = 2000;
                client.SendTimeout = 2000;
                using (NetworkStream stream = client.GetStream())
                {
                    byte[] command = Encoding.ASCII.GetBytes(enabled ? "T 1\n" : "T 0\n");
                    stream.Write(command, 0, command.Length);

                    var response = new StringBuilder();
                    while (response.Length < 128)
                    {
                        int value = stream.ReadByte();
                        if (value < 0 || value == '\n')
                            break;
                        if (value != '\r')
                            response.Append((char)value);
                    }

                    string result = response.ToString().Trim();
                    if (!string.Equals(result, "RPRT 0", StringComparison.Ordinal))
                        throw new IOException(
                            VoiceLocalization.Translate("The rigctl server rejected the PTT command: ") +
                            (result.Length == 0 ? VoiceLocalization.Translate("no response") : result));
                }
            }
        }

        public void Dispose()
        {
            Deactivate();
        }
    }
}
