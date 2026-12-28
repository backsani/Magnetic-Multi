using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>
    /// 인원별 값의 저장 키와, 인원에 맞는 맵 확정.
    /// 키는 MapObjectData.floats 에 "count.인원.이름" 으로 저장한다 (.map 버전 3 유지).
    /// - 예약 이름: visible, x, y, sx, sy
    /// - 그 밖의 이름: 같은 이름의 기존 속성을 덮어씀 (예: count.8.mover.dy, count.8.plate.required)
    /// - 인원 0 은 기본 배치. 위치·크기는 오브젝트 자체 값을 쓰므로 visible 만 저장한다
    /// </summary>
    public static class PlayerCountResolver
    {
        public const int MinCount = 1;
        public const int MaxCount = 8;

        public const string KeyPrefix = "count.";
        public const string Visible = "visible";
        public const string PositionX = "x", PositionY = "y";
        public const string ScaleX = "sx", ScaleY = "sy";
        public const string MoveOffsetX = "mover.dx", MoveOffsetY = "mover.dy";
        public const string RequiredCount = "plate.required";

        public static string Key(int playerCount, string name) => KeyPrefix + playerCount + "." + name;
        public static int Clamp(int playerCount) => Mathf.Clamp(playerCount, MinCount, MaxCount);

        /// <summary>인원별 값이 하나라도 있는지 (불러올 때 PlayerCountLayout 을 붙일지 판단)</summary>
        public static bool HasValues(MapObjectData data)
        {
            foreach (string key in data.floats.Keys)
                if (key.StartsWith(KeyPrefix, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>그 인원의 값이 있는지</summary>
        public static bool HasCount(MapObjectData data, int playerCount)
        {
            string prefix = Key(playerCount, "");
            foreach (string key in data.floats.Keys)
                if (key.StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>그 인원의 값을 키로 기록. 이동량·필요 수는 오브젝트에 그 속성이 있을 때만</summary>
        public static void Write(MapObjectData data, int playerCount, PlayerCountValues v)
        {
            data.SetBool(Key(playerCount, Visible), v.visible);
            data.SetFloat(Key(playerCount, PositionX), v.position.x);
            data.SetFloat(Key(playerCount, PositionY), v.position.y);
            data.SetFloat(Key(playerCount, ScaleX), v.scale.x);
            data.SetFloat(Key(playerCount, ScaleY), v.scale.y);
            if (data.floats.ContainsKey(MoveOffsetX))
            {
                data.SetFloat(Key(playerCount, MoveOffsetX), v.moveOffset.x);
                data.SetFloat(Key(playerCount, MoveOffsetY), v.moveOffset.y);
            }
            if (data.floats.ContainsKey(RequiredCount)) data.SetFloat(Key(playerCount, RequiredCount), v.requiredCount);
        }

        /// <summary>그 인원의 값을 읽는다. 없는 항목은 기본 배치 값</summary>
        public static PlayerCountValues Read(MapObjectData data, int playerCount)
        {
            float Get(string name, float fallback) => data.GetFloat(Key(playerCount, name), fallback);
            return new PlayerCountValues
            {
                playerCount = playerCount,
                visible = data.GetBool(Key(playerCount, Visible), true),
                position = new Vector2(Get(PositionX, data.position.x), Get(PositionY, data.position.y)),
                scale = new Vector2(Get(ScaleX, data.scale.x), Get(ScaleY, data.scale.y)),
                moveOffset = new Vector2(
                    Get(MoveOffsetX, data.GetFloat(MoveOffsetX, 0f)),
                    Get(MoveOffsetY, data.GetFloat(MoveOffsetY, 0f))),
                requiredCount = Mathf.Max(1, Mathf.RoundToInt(Get(RequiredCount, data.GetFloat(RequiredCount, 1f)))),
            };
        }

        /// <summary>
        /// 인원에 맞는 배치만 남긴 새 맵. 원본은 바꾸지 않고, 인원별 값이 없는 맵이면 원본을 그대로 돌려준다.
        /// 나오지 않는 오브젝트는 빠지고, 인원별 키는 제거된다. 호스트가 전송 전에 호출한다.
        /// </summary>
        public static MapData Resolve(MapData source, int playerCount)
        {
            if (!source.objects.Exists(HasValues)) return source;

            int count = Clamp(playerCount);
            var map = new MapData(source.name, source.width, source.height, source.origin)
            {
                ground = source.ground,
                decoration = source.decoration,
                spawns = source.spawns,
                testSpawns = source.testSpawns,
                objects = new List<MapObjectData>(source.objects.Count),
            };
            foreach (var o in source.objects)
            {
                MapObjectData resolved = HasValues(o) ? ResolveObject(o, count) : o;
                if (resolved != null) map.objects.Add(resolved);
            }
            return map;
        }

        /// <summary>이 인원에서 나오지 않으면 null</summary>
        private static MapObjectData ResolveObject(MapObjectData source, int count)
        {
            // 그 인원 → 바로 아래 인원 → ... → 기본(0)
            while (count > 0 && !HasCount(source, count)) count--;

            PlayerCountValues v = Read(source, count);
            if (!v.visible) return null;

            var result = new MapObjectData { type = source.type, position = v.position, scale = v.scale };
            foreach (var kv in source.floats)
                if (!kv.Key.StartsWith(KeyPrefix, StringComparison.Ordinal)) result.floats[kv.Key] = kv.Value;
            foreach (var kv in source.curves) result.curves[kv.Key] = kv.Value;

            string prefix = Key(count, "");
            foreach (var kv in source.floats)
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string name = kv.Key.Substring(prefix.Length);
                if (!IsReserved(name)) result.floats[name] = kv.Value;
            }
            return result;
        }

        private static bool IsReserved(string name) =>
            name == Visible || name == PositionX || name == PositionY || name == ScaleX || name == ScaleY;
    }
}
