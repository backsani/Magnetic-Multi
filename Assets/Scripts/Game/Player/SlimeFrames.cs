namespace MagneticMultiGame.Game.Player
{
    /// <summary>접촉 판정의 모서리와 웹 원본의 4색 팔레트. 동작 윤곽은 SlimeTracks.hlsl에 있다.</summary>
    internal static class SlimeFrames
    {
        // 로비 선택색에서 가장 가까운 미사용 팔레트를 배정한다. 동일한 테스트 색도 구분된다.
        internal static UnityEngine.Color32 PlayerColor(UnityEngine.Color32 requested)
        {
            int used = 0;
            foreach (var avatar in InGame.PlayerAvatar.All)
            {
                if (!avatar) continue;
                var c = avatar.BodyColor.Value;
                int rgb = c.r << 16 | c.g << 8 | c.b;
                for (int i = 0; i < Palette.Length; i++)
                    if (Palette[i][1] == rgb) used |= 1 << i;
            }
            int best = int.MaxValue, selected = 0;
            for (int i = 0; i < Palette.Length; i++)
            {
                int rgb = Palette[i][1];
                int r = (rgb >> 16) - requested.r, g = (rgb >> 8 & 255) - requested.g, b = (rgb & 255) - requested.b;
                int distance = r * r + g * g + b * b + ((used & (1 << i)) == 0 ? 0 : 200000);
                if (distance >= best) continue;
                best = distance;
                selected = rgb;
            }
            return new UnityEngine.Color32((byte)(selected >> 16), (byte)(selected >> 8), (byte)selected, requested.a);
        }

        internal static readonly int[] Corner = { 7, 4, 3, 2, 1, 1, 1 };

        internal static readonly int[][] Palette =
        {
            new[] { 0x591929, 0xff6968, 0xec4859, 0xffba91 },
            new[] { 0x1a285d, 0x6395f8, 0x4d75de, 0xa2deff },
            new[] { 0x174229, 0x9ae660, 0x5ac64e, 0xd0fb80 },
            new[] { 0x62461a, 0xffee64, 0xf8bc36, 0xfffdc1 },
            new[] { 0x392654, 0xbf9fff, 0x936ee2, 0xebcfff },
            new[] { 0x6b311d, 0xff9d53, 0xf7743b, 0xffe289 },
            new[] { 0x133f5a, 0x53ddf1, 0x27b4e0, 0xadfff4 },
            new[] { 0x632146, 0xffa0ce, 0xf362a7, 0xffd6de },
            new[] { 0x293857, 0xe0effe, 0xbcd1f1, 0xffffff },
        };
    }
}
