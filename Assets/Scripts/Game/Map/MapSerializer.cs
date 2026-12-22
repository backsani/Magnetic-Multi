using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>맵 파일 형식이 잘못됐을 때 (한국어 메시지)</summary>
    public class MapFormatException : Exception
    {
        public MapFormatException(string message) : base(message) { }
    }

    /// <summary>
    /// 맵 바이너리(.map) 읽기/쓰기. 모든 숫자는 리틀 엔디언.
    ///
    /// | 크기        | 내용                                         |
    /// |-------------|----------------------------------------------|
    /// | 4           | 매직 "MMGM"                                  |
    /// | 2 (ushort)  | 버전 (현재 3)                                |
    /// | 가변        | 맵 이름 (7비트 길이 접두 + UTF-8, BinaryWriter.Write(string)) |
    /// | 2 + 2       | 너비, 높이 (ushort)                          |
    /// | 4 + 4       | 원점 X, Y (int, 칸 (0,0) 의 월드 칸 좌표)     |
    /// | 너비×높이   | 바닥 레이어 (byte = MapGround, 아래 행부터)  |
    /// | 너비×높이   | 장식 레이어 (byte, 0 = 없음)                 |
    /// | 2 (ushort)  | 스폰 지점 수 N                               |
    /// | N × (2+2)   | 스폰 칸 X, Y (ushort)                        |
    /// | (버전 2~)   | 오브젝트 레이어 (아래)                       |
    /// | (버전 3~) 2 | 테스트 플레이어 칸 수 T (ushort)             |
    /// | T × (2+2)   | 테스트 플레이어 칸 X, Y (ushort)             |
    /// | 4 (uint)    | 앞의 모든 바이트의 CRC32                     |
    ///
    /// 오브젝트 레이어 (버전 2)
    /// | 2 (ushort)  | 오브젝트 수 M                                |
    /// | M ×         | 종류(byte) / 위치 X,Y (float) / 크기 X,Y (float) / 속성 수(ushort) / 속성들 |
    /// | 속성        | 키(string) / 형식(byte: 0=숫자, 1=곡선) / 숫자(float) 또는 곡선(키 수 ushort + 키마다 time,value,inTangent,outTangent float) |
    /// </summary>
    public static class MapSerializer
    {
        public const string FileExtension = ".map";
        private static readonly byte[] Magic = { (byte)'M', (byte)'M', (byte)'G', (byte)'M' };
        public const ushort CurrentVersion = 3;
        private const byte PropFloat = 0, PropCurve = 1;

        public static byte[] Write(MapData map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            Validate(map);

            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms, Encoding.UTF8, true))
                {
                    w.Write(Magic);
                    w.Write(CurrentVersion);
                    w.Write(map.name ?? string.Empty);
                    w.Write((ushort)map.width);
                    w.Write((ushort)map.height);
                    w.Write(map.origin.x);
                    w.Write(map.origin.y);
                    w.Write(map.ground);
                    w.Write(map.decoration);
                    WriteCells(w, map.spawns);
                    WriteObjects(w, map);
                    WriteCells(w, map.testSpawns);
                }
                byte[] body = ms.ToArray();
                uint crc = Crc32(body, 0, body.Length);
                var result = new byte[body.Length + 4];
                Buffer.BlockCopy(body, 0, result, 0, body.Length);
                BitConverter.GetBytes(crc).CopyTo(result, body.Length);
                return result;
            }
        }

        public static MapData Read(byte[] data)
        {
            if (data == null || data.Length < 4 + 2 + 1 + 4 + 8 + 2 + 4)
                throw new MapFormatException("맵 파일이 너무 짧습니다.");

            for (int i = 0; i < Magic.Length; i++)
                if (data[i] != Magic[i]) throw new MapFormatException("맵 파일이 아닙니다 (MMGM 헤더 없음).");

            uint stored = BitConverter.ToUInt32(data, data.Length - 4);
            uint actual = Crc32(data, 0, data.Length - 4);
            if (stored != actual) throw new MapFormatException("맵 파일이 손상되었습니다 (CRC 불일치).");

            try
            {
                using (var r = new BinaryReader(new MemoryStream(data, 0, data.Length - 4), Encoding.UTF8))
                {
                    r.ReadBytes(Magic.Length);
                    ushort version = r.ReadUInt16();
                    if (version < 1 || version > CurrentVersion)
                        throw new MapFormatException($"지원하지 않는 맵 버전입니다 (파일 {version}, 지원 1~{CurrentVersion}).");

                    string name = r.ReadString();
                    int width = r.ReadUInt16();
                    int height = r.ReadUInt16();
                    var origin = new Vector2Int(r.ReadInt32(), r.ReadInt32());
                    if (width <= 0 || height <= 0 || width > MapData.MaxSize || height > MapData.MaxSize)
                        throw new MapFormatException($"맵 크기가 잘못되었습니다 ({width}x{height}).");

                    var map = new MapData(name, width, height, origin);
                    int cells = width * height;
                    map.ground = ReadExact(r, cells, "바닥 레이어");
                    map.decoration = ReadExact(r, cells, "장식 레이어");

                    ReadCells(r, map, map.spawns);
                    if (version >= 2) ReadObjects(r, map);
                    if (version >= 3) ReadCells(r, map, map.testSpawns);
                    return map;
                }
            }
            catch (EndOfStreamException)
            {
                throw new MapFormatException("맵 파일이 중간에 끊겼습니다.");
            }
        }

        /// <summary>파일 전체를 읽지 않고 맵 이름만 (목록 표시용). 실패하면 null</summary>
        public static string TryReadName(byte[] data)
        {
            try
            {
                using (var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8))
                {
                    byte[] magic = r.ReadBytes(Magic.Length);
                    for (int i = 0; i < Magic.Length; i++) if (magic[i] != Magic[i]) return null;
                    r.ReadUInt16();
                    return r.ReadString();
                }
            }
            catch (Exception) { return null; }
        }

        private static void WriteCells(BinaryWriter w, List<Vector2Int> cells)
        {
            w.Write((ushort)cells.Count);
            foreach (var c in cells)
            {
                w.Write((ushort)c.x);
                w.Write((ushort)c.y);
            }
        }

        private static void ReadCells(BinaryReader r, MapData map, List<Vector2Int> into)
        {
            int count = r.ReadUInt16();
            for (int i = 0; i < count; i++)
            {
                var cell = new Vector2Int(r.ReadUInt16(), r.ReadUInt16());
                if (map.InBounds(cell.x, cell.y)) into.Add(cell);
            }
        }

        private static void WriteObjects(BinaryWriter w, MapData map)
        {
            w.Write((ushort)map.objects.Count);
            foreach (var o in map.objects)
            {
                w.Write((byte)o.type);
                w.Write(o.position.x);
                w.Write(o.position.y);
                w.Write(o.scale.x);
                w.Write(o.scale.y);
                w.Write((ushort)(o.floats.Count + o.curves.Count));
                foreach (var kv in o.floats)
                {
                    w.Write(kv.Key);
                    w.Write(PropFloat);
                    w.Write(kv.Value);
                }
                foreach (var kv in o.curves)
                {
                    w.Write(kv.Key);
                    w.Write(PropCurve);
                    w.Write((ushort)kv.Value.Length);
                    foreach (var k in kv.Value)
                    {
                        w.Write(k.time);
                        w.Write(k.value);
                        w.Write(k.inTangent);
                        w.Write(k.outTangent);
                    }
                }
            }
        }

        private static void ReadObjects(BinaryReader r, MapData map)
        {
            int count = r.ReadUInt16();
            for (int i = 0; i < count; i++)
            {
                var o = new MapObjectData
                {
                    type = (MapObjectType)r.ReadByte(),
                    position = new Vector2(r.ReadSingle(), r.ReadSingle()),
                    scale = new Vector2(r.ReadSingle(), r.ReadSingle()),
                };
                int props = r.ReadUInt16();
                for (int p = 0; p < props; p++)
                {
                    string key = r.ReadString();
                    byte kind = r.ReadByte();
                    if (kind == PropFloat)
                    {
                        o.floats[key] = r.ReadSingle();
                    }
                    else if (kind == PropCurve)
                    {
                        int keys = r.ReadUInt16();
                        var frames = new Keyframe[keys];
                        for (int k = 0; k < keys; k++)
                            frames[k] = new Keyframe(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        o.curves[key] = frames;
                    }
                    else throw new MapFormatException($"알 수 없는 오브젝트 속성 형식입니다 ({kind}).");
                }
                map.objects.Add(o);
            }
        }

        private static byte[] ReadExact(BinaryReader r, int count, string what)
        {
            byte[] bytes = r.ReadBytes(count);
            if (bytes.Length != count) throw new MapFormatException($"맵 파일의 {what}가 부족합니다.");
            return bytes;
        }

        private static void Validate(MapData map)
        {
            int cells = map.width * map.height;
            if (map.width <= 0 || map.height <= 0 || map.width > MapData.MaxSize || map.height > MapData.MaxSize)
                throw new MapFormatException($"맵 크기는 1~{MapData.MaxSize} 이어야 합니다.");
            if (map.ground == null || map.ground.Length != cells || map.decoration == null || map.decoration.Length != cells)
                throw new MapFormatException("레이어 크기가 맵 크기와 다릅니다.");
            if (map.spawns.Count > ushort.MaxValue || map.testSpawns.Count > ushort.MaxValue)
                throw new MapFormatException("스폰 지점이 너무 많습니다.");
            if (map.objects.Count > ushort.MaxValue)
                throw new MapFormatException("오브젝트가 너무 많습니다.");
        }

        // ---- CRC32 (IEEE 802.3) ----
        private static uint[] crcTable;

        private static uint Crc32(byte[] data, int offset, int count)
        {
            if (crcTable == null)
            {
                crcTable = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint c = i;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    crcTable[i] = c;
                }
            }
            uint crc = 0xFFFFFFFFu;
            for (int i = offset; i < offset + count; i++) crc = crcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }
    }
}
