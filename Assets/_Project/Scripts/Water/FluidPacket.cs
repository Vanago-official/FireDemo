using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Мережевий пакет рідини (сервер → клієнти): змінені частинки й зниклі id.
    /// Частинка — 10 байтів: id (ushort), позиція (3 × short, 1 см, ±327 м), прапорці, об'єм (1/16 частинки).
    /// </summary>
    public static class FluidPacket
    {
        public const string MessageName = "FireDemo.Fluid";
        const float PositionScale = 100f;
        const int ParticleBytes = 10;

        const byte FlagAirborne = 1;
        const byte FlagElectrified = 2;

        public struct Particle
        {
            public ushort Id;
            public Vector3 Position;
            public bool Airborne;
            public bool Electrified;
            /// <summary>Об'єм у частках стандартної частинки (1 — звичайна; злиті — більші).</summary>
            public float Size;
        }

        /// <summary>Стиснутий стан частинки: змінився — треба надіслати.</summary>
        public static ulong Pack(in Particle p)
        {
            ulong x = (ushort)Coord(p.Position.x), y = (ushort)Coord(p.Position.y), z = (ushort)Coord(p.Position.z);
            ulong flags = Flags(p), size = SizeByte(p.Size);
            return x | (y << 16) | (z << 32) | (flags << 48) | (size << 56);
        }

        public static int SizeOf(int updates, int removed) => 1 + 2 + updates * ParticleBytes + 2 + removed * 2;

        public static void Write(FastBufferWriter writer, bool full, List<Particle> updates, List<ushort> removed)
        {
            writer.WriteValueSafe(full);
            writer.WriteValueSafe((ushort)updates.Count);
            foreach (var p in updates)
            {
                writer.WriteValueSafe(p.Id);
                writer.WriteValueSafe(Coord(p.Position.x));
                writer.WriteValueSafe(Coord(p.Position.y));
                writer.WriteValueSafe(Coord(p.Position.z));
                writer.WriteValueSafe(Flags(p));
                writer.WriteValueSafe(SizeByte(p.Size));
            }
            writer.WriteValueSafe((ushort)removed.Count);
            foreach (var id in removed) writer.WriteValueSafe(id);
        }

        public static void Read(FastBufferReader reader, out bool full, List<Particle> updates, List<ushort> removed)
        {
            updates.Clear();
            removed.Clear();
            reader.ReadValueSafe(out full);
            reader.ReadValueSafe(out ushort count);
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ushort id);
                reader.ReadValueSafe(out short x);
                reader.ReadValueSafe(out short y);
                reader.ReadValueSafe(out short z);
                reader.ReadValueSafe(out byte flags);
                reader.ReadValueSafe(out byte size);
                updates.Add(new Particle
                {
                    Id = id,
                    Position = new Vector3(x, y, z) / PositionScale,
                    Airborne = (flags & FlagAirborne) != 0,
                    Electrified = (flags & FlagElectrified) != 0,
                    Size = size / 16f,
                });
            }
            reader.ReadValueSafe(out ushort removedCount);
            for (int i = 0; i < removedCount; i++)
            {
                reader.ReadValueSafe(out ushort id);
                removed.Add(id);
            }
        }

        /// <summary>Пакет у буфер потрібного розміру (виклик звільняє його сам через using).</summary>
        public static FastBufferWriter Build(bool full, List<Particle> updates, List<ushort> removed)
        {
            var writer = new FastBufferWriter(SizeOf(updates.Count, removed.Count), Allocator.Temp);
            Write(writer, full, updates, removed);
            return writer;
        }

        static short Coord(float v) => (short)Mathf.Clamp(Mathf.RoundToInt(v * PositionScale), -32767, 32767);

        static byte Flags(in Particle p) => (byte)((p.Airborne ? FlagAirborne : 0) | (p.Electrified ? FlagElectrified : 0));

        static byte SizeByte(float size) => (byte)Mathf.Clamp(Mathf.RoundToInt(size * 16f), 1, 255);
    }
}
