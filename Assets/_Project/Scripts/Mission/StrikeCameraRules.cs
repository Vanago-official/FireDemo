using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>Кадр камери поразки: де камера, куди дивиться, FOV і нахил горизонту.</summary>
    public readonly struct StrikeCameraPose
    {
        public readonly Vector3 Eye, Look;
        public readonly float Fov, Roll;

        public StrikeCameraPose(Vector3 eye, Vector3 look, float fov, float roll)
        {
            Eye = eye;
            Look = look;
            Fov = fov;
            Roll = roll;
        }
    }

    /// <summary>
    /// Чиста логіка кінокамери поразки (ракета влучає в поверх з гравцями). Камера знизу з вулиці по інший бік
    /// від траси ракети: повільний наїзд і завал горизонту → перед появою ракети погляд тягнеться в небо →
    /// ракета перетинає кадр у ціль → удар: камеру відкидає назад, FOV б'є ширше, горизонт хитає, далі повільний
    /// облет руїни. Перемотка «плівки» — той самий шлях задом наперед.
    /// </summary>
    public static class StrikeCameraRules
    {
        /// <summary>Скільки секунд до появи ракети погляд починає тягнутися в небо.</summary>
        public const float Anticipation = 0.6f;
        /// <summary>
        /// Наскільки погляд тягнеться від цілі до точки появи ракети (0 — лише ціль, 1 — у ракету). Ракета стартує
        /// на 80 м угорі: більше — і в кадрі саме небо (перевірено прев'ю), менше — без «очікування».
        /// </summary>
        public const float LookUp = 0.05f;

        /// <summary>
        /// Час камери: від початку поразки до кінця екрана GAME OVER — уперед; на перемотці — назад до нуля.
        /// </summary>
        public static float CameraTime(double elapsed, float strike, float screen, float rewind)
        {
            float hold = strike + screen;
            if (elapsed <= hold) return Mathf.Max(0f, (float)elapsed);
            float p = rewind > 0f ? Mathf.Clamp01((float)(elapsed - hold) / rewind) : 1f;
            return hold * (1f - CinematicMath.Ease(CinematicEase.InOut, p));
        }

        /// <summary>
        /// Стартова точка камери: на вулиці (x у <paramref name="streetX"/>), низько, по інший бік від ракети,
        /// щоб та летіла через кадр.
        /// </summary>
        public static Vector3 Eye(Vector3 target, Vector3 missileFrom, Vector2 streetX)
        {
            float side = missileFrom.z >= target.z ? -1f : 1f;
            var eye = new Vector3(target.x - 13f, 1.4f, target.z + side * 12f);
            eye.x = Mathf.Clamp(eye.x, streetX.x, streetX.y);
            return eye;
        }

        public static StrikeCameraPose Evaluate(Vector3 target, Vector3 missileFrom, float time, float impactAt, float flight, Vector2 streetX)
        {
            var eye0 = Eye(target, missileFrom, streetX);
            float approach = impactAt > 0f ? Mathf.Clamp01(time / impactAt) : 1f;

            // Наїзд і напруга: камера підповзає до будинку, зум тісніший, горизонт завалюється.
            var eye = Vector3.Lerp(eye0, eye0 + (target - eye0) * 0.18f, CinematicMath.Ease(CinematicEase.InOut, approach));
            float fov = Mathf.Lerp(52f, 40f, CinematicMath.Ease(CinematicEase.In, approach));
            float roll = Mathf.Lerp(0f, 5f, approach);

            // Погляд: перед появою ракети — у небо, звідки вона прилетить; потім за ракетою в ціль.
            var look = target;
            float flyStart = impactAt - flight;
            if (time < flyStart)
            {
                float pre = Mathf.Clamp01((time - (flyStart - Anticipation)) / Anticipation);
                look = Vector3.Lerp(target, missileFrom, LookUp * CinematicMath.Ease(CinematicEase.InOut, pre));
            }
            else if (time < impactAt)
            {
                float k = flight > 0f ? (time - flyStart) / flight : 1f;
                var missile = Vector3.Lerp(missileFrom, target, k);
                // Погляд опускається разом із ракетою: вона влітає згори в кадр і врізається в ціль.
                look = Vector3.Lerp(target, missile, LookUp * (1f - k));
            }

            // Удар: відкид назад і вгору, FOV б'є ширше, горизонт хитає; далі повільний облет.
            float age = time - impactAt;
            if (age >= 0f)
            {
                var away = eye0 - target;
                away.y = 0f;
                away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.left;
                float kick = CinematicMath.Ease(CinematicEase.Out, Mathf.Clamp01(age / 0.35f));
                eye += away * 3.5f * kick + Vector3.up * 0.8f * kick;
                fov += 26f * CinematicMath.Decay(age, 1.6f) + 12f * kick;
                roll = Mathf.Lerp(roll, -4f, kick) - 9f * CinematicMath.Decay(age, 1.2f);
                eye = target + Quaternion.Euler(0f, -3f * age, 0f) * (eye - target);
            }
            return new StrikeCameraPose(eye, look, fov, roll);
        }
    }
}
