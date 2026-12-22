using System;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEngine;

namespace CarCrash
{
    // A direct, non-contact race between two friends on a private IPv4 network.
    // Local physics, gate checks and the wallet always belong to this device.
    public sealed class CoastDuel : IDisposable
    {
        private const int Port = 39642;
        private const int Protocol = 0x43435203;
        private const int Length = 56;
        private enum Packet { Join, Offer, Ready, Running, Finished, Left }
        private readonly byte[] _in = new byte[Length + 1], _out = new byte[Length];
        private readonly BinaryReader _reader;
        private readonly BinaryWriter _writer;
        private readonly Socket _socket;
        private IPEndPoint _peer;
        private int _id, _sent, _received;
        private float _last, _next, _green;
        private Packet _state;
        private bool _disposed;
        private readonly int _car;
        private float _finish = -1;
        public int Course { get; private set; }
        public bool Host { get; }
        public int Pin { get; }
        public int Rival { get; private set; }
        public Vector3 Position { get; private set; }
        public float Yaw { get; private set; }
        public float Speed { get; private set; }
        public int Gates { get; private set; }
        public float RivalTime { get; private set; } = -1;
        public bool Started => _state is Packet.Running or Packet.Finished;
        public bool Disconnected { get; private set; }
        public float Remaining(float now) => _green - now;

        public static bool Local(IPAddress ip)
        {
            if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = ip.GetAddressBytes();
            return b[0] == 10 || b[0] == 127 || b[0] == 192 && b[1] == 168 ||
                b[0] == 172 && b[1] >= 16 && b[1] <= 31 || b[0] == 169 && b[1] == 254;
        }

        public static string Address()
        {
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var address in adapter.GetIPProperties().UnicastAddresses)
                        if (Local(address.Address) && !IPAddress.IsLoopback(address.Address))
                            return address.Address.ToString();
                }
            }
            catch (Exception) { /* Some mobile runtimes expose only the DNS API. */ }
            try
            {
                foreach (var ip in Dns.GetHostAddresses(Dns.GetHostName()))
                    if (Local(ip) && !IPAddress.IsLoopback(ip)) return ip.ToString();
            }
            catch (Exception) { }
            return "";
        }

        public CoastDuel(IPAddress address, int pin, int car, int course, float now)
        {
            Host = address == null;
            if (!Host && !Local(address)) throw new ArgumentException("Join with the host's local address.");
            Pin = pin;
            _car = car;
            Course = course;
            _last = now;
            _reader = new BinaryReader(new MemoryStream(_in));
            _writer = new BinaryWriter(new MemoryStream(_out));
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                _socket.Bind(new IPEndPoint(IPAddress.Any, Host ? Port : 0));
                _socket.Blocking = false;
                if (!Host)
                {
                    _peer = new IPEndPoint(address, Port);
                    _id = Guid.NewGuid().GetHashCode() | 1;
                }
            }
            catch { Dispose(); throw; }
        }

        public void Tick(float now, Vector3 pos, float yaw, float speed, int gates)
        {
            if (_disposed || Disconnected) return;
            try
            {
                for (int packet = 0; packet < 12 && _socket.Poll(0, SelectMode.SelectRead); packet++)
                {
                    EndPoint sender = new IPEndPoint(IPAddress.Any, 0);
                    if (_socket.ReceiveFrom(_in, ref sender) != Length) continue;
                    Read(now, (IPEndPoint)sender);
                }
                if (now - _last > (Host && _peer == null ? 120 : 10)) Disconnected = true;
                if (_peer == null || now < _next || Disconnected) return;
                _next = now + (Started ? .05f : .15f);
                _writer.BaseStream.Position = 0;
                _writer.Write(Protocol); _writer.Write(Pin); _writer.Write(_id); _writer.Write(++_sent);
                _writer.Write((int)_state); _writer.Write(Course); _writer.Write(_car);
                _writer.Write(pos.x); _writer.Write(pos.z); _writer.Write(yaw);
                _writer.Write(speed); _writer.Write(gates); _writer.Write(_finish); _writer.Write(Started ? Remaining(now) : 0f);
                _socket.SendTo(_out, _peer);
            }
            catch (SocketException ex) when (ex.SocketErrorCode is SocketError.WouldBlock or SocketError.MessageSize) { }
            catch (SocketException) { Disconnected = true; }
        }

        private void Read(float now, IPEndPoint sender)
        {
            if (!Local(sender.Address) || _peer != null && !_peer.Equals(sender)) return;
            _reader.BaseStream.Position = 0;
            if (_reader.ReadInt32() != Protocol || _reader.ReadInt32() != Pin) return;
            int id = _reader.ReadInt32(), sequence = _reader.ReadInt32();
            var kind = (Packet)_reader.ReadInt32();
            int course = _reader.ReadInt32(), rival = _reader.ReadInt32();
            var position = new Vector3(_reader.ReadSingle(), 0, _reader.ReadSingle());
            float yaw = _reader.ReadSingle(), speed = _reader.ReadSingle();
            int gates = _reader.ReadInt32();
            float finish = _reader.ReadSingle(), remaining = _reader.ReadSingle();
            if (id == 0 || _id != 0 && _id != id || sequence <= _received || (uint)kind > (uint)Packet.Left ||
                (uint)course >= TimeTrialCareer.Levels.Length || (uint)rival > 99 ||
                !(Mathf.Abs(position.x) < 500 && Mathf.Abs(position.z) < 850 &&
                  Mathf.Abs(yaw) <= 360 && speed >= 0 && speed < 500 && gates >= 0 && gates <= 10 &&
                  remaining <= 4 && remaining >= -3600 && finish >= -1 && finish <= 3600)) return;
            if (_peer == null && kind != Packet.Join) return;
            if (_peer != null && kind == Packet.Left) { Disconnected = true; return; }
            if (Host && _peer == null)
            {
                _peer = sender;
                _id = id;
                _state = Packet.Offer;
            }
            else if (!Host && kind == Packet.Offer && _state == Packet.Join)
            {
                Course = course;
                _state = Packet.Ready;
            }
            else if (Host && kind == Packet.Ready && _state == Packet.Offer)
            {
                _green = now + 3.25f;
                _state = Packet.Running;
            }
            else if (!Host && kind == Packet.Running && _state == Packet.Ready)
            {
                _green = now + remaining;
                _state = Packet.Running;
            }
            _last = now;
            _received = sequence;
            Rival = rival;
            Position = position;
            Speed = speed;
            Yaw = yaw;
            Gates = gates;
            if (kind == Packet.Finished && Started) RivalTime = finish;
        }

        public void Finish(float seconds)
        {
            if (_state != Packet.Running) return;
            _state = Packet.Finished;
            _finish = seconds;
            _next = 0;
        }
        public void Dispose()
        {
            if (_disposed) return;
            if (_peer != null && !Disconnected)
            {
                if (_state != Packet.Finished) _state = Packet.Left;
                for (int i = 0; i < 3; i++)
                {
                    _next = 0;
                    Tick(Time.realtimeSinceStartup, Position, 0, 0, 0);
                }
            }
            _disposed = true;
            _socket.Dispose();
            _reader.Dispose();
            _writer.Dispose();
        }
    }
}
