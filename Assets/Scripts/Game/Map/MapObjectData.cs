using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>맵 오브젝트 종류 (바이너리에 byte 로 저장, 값을 바꾸지 말 것)</summary>
    public enum MapObjectType : byte
    {
        None = 0,
        FixedMagnet = 1,
        MagnetBox = 2,
        PlainBox = 3,
        PoleSwitch = 4,
        PressurePlate = 5,
        Gate = 6,
        MovingPlatform = 7,
        Key = 8,
        GoalDoor = 9,
        Spike = 10,
        SolidBlock = 11,
    }

    /// <summary>
    /// 맵 오브젝트 하나 (종류 + 위치 + 크기 + 인스펙터 값).
    /// 인스펙터 값은 "키 → 숫자" 또는 "키 → 곡선" 으로 저장한다 (IMapObjectProperties 가 읽고 씀).
    /// 키 기반이라 컴포넌트에 값이 추가되어도 예전 맵 파일을 그대로 읽을 수 있다 (없는 키는 기본값).
    /// </summary>
    [Serializable]
    public class MapObjectData
    {
        public MapObjectType type;
        public Vector2 position;
        public Vector2 scale = Vector2.one;
        public readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        public readonly Dictionary<string, Keyframe[]> curves = new Dictionary<string, Keyframe[]>();

        public void SetFloat(string key, float value) => floats[key] = value;
        public float GetFloat(string key, float fallback) => floats.TryGetValue(key, out float v) ? v : fallback;
        public int GetInt(string key, int fallback) => floats.TryGetValue(key, out float v) ? Mathf.RoundToInt(v) : fallback;
        public bool GetBool(string key, bool fallback) => floats.TryGetValue(key, out float v) ? v > 0.5f : fallback;
        public void SetBool(string key, bool value) => floats[key] = value ? 1f : 0f;

        public void SetCurve(string key, AnimationCurve curve)
        {
            if (curve != null) curves[key] = curve.keys;
        }

        public AnimationCurve GetCurve(string key, AnimationCurve fallback) =>
            curves.TryGetValue(key, out Keyframe[] keys) && keys.Length > 0 ? new AnimationCurve(keys) : fallback;
    }

    /// <summary>맵에 저장되는 인스펙터 값을 가진 컴포넌트가 구현한다.</summary>
    public interface IMapObjectProperties
    {
        void WriteProperties(MapObjectData data);
        void ReadProperties(MapObjectData data);
    }
}
