using UnityEngine;

namespace MagneticMultiGame.Game.Player
{
    // 원본 world.js의 화면 좌표(아래가 +Y), 라디안 기준. 실제 몸의 위치에서만 Y축을 뒤집는다.
    internal struct SlimeOrbit
    {
        internal float Angle, Load;
        internal bool Sliding, Balance;
        private float speed, loadV, baseLoad, baseV, pop, popV, seat, draw;
        private float firstFace, slideAge;
        private bool firstStep, manualTurn;
        internal float Tilt => Angle - Mathf.Round(Angle / Mathf.PI) * Mathf.PI;
        internal bool CanSettle(bool pair) => !Sliding && !Balance && draw == 0 &&
            Mathf.Abs(Mathf.Sin(Angle)) < .31f && Mathf.Abs(speed) < .14f && !(pair && manualTurn);

        internal void Settle(float fraction)
        {
            Angle -= Tilt * fraction;
            speed = 0;
            if (fraction >= 1) manualTurn = false;
        }

        // 렌더러가 이미 풀린 접합부의 상태를 읽는다. 표시용 높이는 물리 계산에 넣지 않는다.
        internal bool AtRest => !Sliding && seat == 1 && draw == 0 && pop == 0 &&
            Mathf.Abs(speed) < .0001f && Mathf.Abs(Load) + Mathf.Abs(baseLoad) < .0005f &&
            Mathf.Abs(loadV) + Mathf.Abs(baseV) < .001f && Mathf.Abs(Mathf.Sin(Angle)) < .02f;
        internal float Bounce => pop;
        internal float Seat => Mathf.Min(1, seat * 1.15f);
        internal bool Pressing { get; private set; }
        internal float BaseLoad => baseLoad;
        internal bool Settled => seat > .95f && Mathf.Abs(pop) < .06f &&
            Mathf.Abs(Load) < .10f && Mathf.Abs(baseLoad) < .10f;
        internal bool SideBySide => !Sliding && draw == 0 && Mathf.Abs(Mathf.Sin(Angle)) <= (manualTurn ? .02f : .055f);

        internal SlimeOrbit(Vector2 delta)
        {
            this = default;
            Angle = Mathf.Atan2(-delta.y, delta.x);
            Sliding = Mathf.Min(Mathf.Abs(delta.x), Mathf.Abs(delta.y)) * PlayerMotor.Pixels > 1;
            firstStep = true;
            firstFace = Mathf.Round(Angle * 2 / Mathf.PI) * Mathf.PI / 2;
            if (!Sliding) popV = 13;
        }

        internal void Step(Vector2 input, float pull, float dt, float fieldTurn, float fieldLoad)
        {
            // 웹은 관절을 만든 다음 틱부터 안착 스프링을 진행한다.
            if (firstStep) { firstStep = false; return; }
            input.y = -input.y;
            Balance = pull > 0 || (Balance && input == Vector2.zero && (draw > 0 ||
                Mathf.Abs(Load) + Mathf.Abs(baseLoad) + Mathf.Abs(loadV) + Mathf.Abs(baseV) > .015f));
            draw = Mathf.Max(Mathf.Clamp01((pull - .13f) / .87f), draw - dt * 6);
            if (Sliding)
            {
                float side = Mathf.Cos(firstFace);
                Sliding = input.y == 0 && pull == 0 && slideAge <= .46f &&
                    (input.x == 0 || (Mathf.Abs(side) > .5f && input.x * side <= 0));
                if (Sliding)
                {
                    slideAge += dt;
                    Angle = Mathf.MoveTowards(Angle, firstFace, Mathf.Min(2.9f, 1.1f + Mathf.Abs(firstFace - Angle) * 10) * dt);
                    if (Angle == firstFace) { Sliding = false; popV = 7; }
                    return;
                }
            }
            seat = Mathf.Min(1, seat + dt * 8);
            popV += (-205 * pop - 9 * popV) * dt;
            pop += popV * dt;
            // 도트 하중의 반 단계보다 작은 잔진동은 다음 입력의 반올림을 흔들지 않는다.
            if (pop * pop * 205 + popV * popV < .025f) pop = popV = 0;
            float nx = Mathf.Cos(Angle), ny = Mathf.Sin(Angle);
            if (Mathf.Abs(nx) < .26f && input.y * ny > 0 && input.x == 0)
            {
                float crown = SlimeShape.Round(Angle / Mathf.PI - .5f) * Mathf.PI + Mathf.PI * .5f;
                float remaining = crown - Angle;
                if (Mathf.Abs(remaining) < .015f)
                {
                    Angle = crown;
                    speed = fieldTurn = 0;
                    nx = 0;
                    ny = Mathf.Sign(ny);
                }
                else fieldTurn = Mathf.Clamp(remaining * 6, -1.2f, 1.2f);
            }
            if (Mathf.Abs(input.y * nx - input.x * ny) > .3f) manualTurn = true;
            float magnitude = Mathf.Max(1, input.magnitude);
            float target = Mathf.Clamp(-(input.x * nx + input.y * ny) / magnitude, -1, 1);
            Pressing = target > .5f;
            float turn = (-input.x * ny + input.y * nx) / magnitude;
            if (target > .94f || target < -.998f) turn = 0;
            float wanted = Mathf.Clamp(turn * 1.7f + fieldTurn, -2.5f, 2.5f);
            speed += (wanted - speed) * (1 - Mathf.Exp(-(Mathf.Abs(target) > .94f ? 30 : 12) * dt));
            Angle = (Angle + speed * dt) % (2 * Mathf.PI);
            float outward = Mathf.Max(0, -target);
            float drag = .34f * Mathf.Min(1, Mathf.Abs(turn)) * (1 - Mathf.Abs(target));
            float goal = Mathf.Clamp((outward > 0 ? -1.28f * outward / (1 + .6f * outward) : target)
                - drag + fieldLoad, -.80f, 1);
            bool pulling = outward > 0 || Load < -.01f;
            loadV += ((pulling ? 315 : 245) * (goal - Load) - (pulling ? 28 : goal > Load ? 20 : 13) * loadV) * dt;
            Load += loadV * dt;
            baseV += ((pulling ? 245 : 140) * (Load - baseLoad) - (pulling ? 24 : Load > baseLoad ? 17 : 12) * baseV) * dt;
            baseLoad += baseV * dt;
        }

        internal void Stop(float angle)
        {
            Angle = angle;
            speed = 0;
            Sliding = false;
        }

        internal void Poses(int rise, out uint a, out uint b)
        {
            if (Sliding) { a = b = 0; return; }
            float extra = draw * Mathf.Clamp(1 + Mathf.Min(0, rise) * .09f, .44f, 1);
            a = SlimeShape.Pose(Angle, .736f * seat, -speed * .16f, Mathf.Clamp(baseLoad + pop, -.8f, 1.07f) - extra);
            b = SlimeShape.Pose(Angle + Mathf.PI, .80f * seat, -speed * .45f,
                Mathf.Clamp(Load * .9f + pop, -.72f, 1.02f) - 1.08f * extra);
        }
    }
}
