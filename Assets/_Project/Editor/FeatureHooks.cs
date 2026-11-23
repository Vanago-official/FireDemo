using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FireDemo.Core;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Крок побудови локації від фічі: <c>static void Step(LevelBuildContext ctx)</c>.
    /// Викликається в кінці <see cref="StreetLevelBuilder"/> (до злиття статичних мешів), у порядку <see cref="Order"/>.
    /// Так кожна фіча кладе свої об'єкти в рівень зі свого файлу, не правлячи спільний білдер.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class LevelBuildStepAttribute : Attribute
    {
        public readonly int Order;
        public LevelBuildStepAttribute(int order = 0) => Order = order;
    }

    /// <summary>
    /// Крок налаштування сцени від фічі: <c>static void Step(GameSetupContext ctx)</c>.
    /// Викликається в кінці <c>Build Main Scene</c> і <c>Rebuild Level</c> (до <see cref="AudioBuilder.Apply"/>):
    /// компоненти на <c>[Game]</c>, посилання на об'єкти рівня, UI.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class GameSetupStepAttribute : Attribute
    {
        public readonly int Order;
        public GameSetupStepAttribute(int order = 0) => Order = order;
    }

    /// <summary>Що доступно кроку побудови локації.</summary>
    public sealed class LevelBuildContext
    {
        /// <summary>Корінь "Level".</summary>
        public Transform Root;
        public StreetConfig Config;
        /// <summary>Висота підлоги поверху (з 1), м.</summary>
        public float FloorBase(int floor) => (floor - 1) * Config.FloorHeight;
        /// <summary>Якір за шляхом від кореня Level (див. <see cref="LevelAnchors"/>); null — немає.</summary>
        public Transform Anchor(string path) => Root.Find(path);
        /// <summary>Група-дитина Level (створюється, якщо немає).</summary>
        public Transform Group(string name)
        {
            var t = Root.Find(name);
            if (t != null) return t;
            t = new GameObject(name).transform;
            t.SetParent(Root, false);
            return t;
        }
    }

    /// <summary>Що доступно кроку налаштування сцени.</summary>
    public sealed class GameSetupContext
    {
        /// <summary>Мережевий об'єкт "[Game]" (системи фіч).</summary>
        public GameObject Game;
        /// <summary>"[Network]" (NetworkManager, GameContext, SoundPool).</summary>
        public GameObject Network;
        public GameContext Context;
        public Transform Level;
    }

    /// <summary>Запуск кроків фіч (пошук методів з атрибутами через <see cref="TypeCache"/>).</summary>
    public static class FeatureHooks
    {
        public static void RunLevelSteps(LevelBuildContext ctx) =>
            Run<LevelBuildStepAttribute>(a => a.Order, new object[] { ctx });

        public static void RunGameSetupSteps(GameSetupContext ctx) =>
            Run<GameSetupStepAttribute>(a => a.Order, new object[] { ctx });

        static void Run<T>(Func<T, int> order, object[] args) where T : Attribute
        {
            var methods = new List<(int order, MethodInfo method)>();
            foreach (var m in TypeCache.GetMethodsWithAttribute<T>())
            {
                if (!m.IsStatic)
                {
                    Debug.LogError($"[Setup] {m.DeclaringType?.Name}.{m.Name}: step must be static");
                    continue;
                }
                methods.Add((order(m.GetCustomAttribute<T>()), m));
            }
            foreach (var (_, m) in methods.OrderBy(x => x.order).ThenBy(x => x.method.DeclaringType?.FullName).ThenBy(x => x.method.Name))
            {
                try
                {
                    m.Invoke(null, args);
                }
                catch (TargetInvocationException e)
                {
                    Debug.LogException(e.InnerException ?? e);
                }
            }
        }
    }
}
