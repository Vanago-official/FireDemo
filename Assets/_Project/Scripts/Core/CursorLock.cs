using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Єдине місце керування курсором. Стан зберігає сам Unity (<see cref="Cursor.lockState"/>),
    /// тут лише зручні обгортки: курсор захоплено — гравець керує, вільний — відкрите меню.
    /// </summary>
    public static class CursorLock
    {
        public static bool IsLocked => Cursor.lockState == CursorLockMode.Locked;

        public static void Lock()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public static void Unlock()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public static void Toggle()
        {
            if (IsLocked) Unlock();
            else Lock();
        }
    }
}
