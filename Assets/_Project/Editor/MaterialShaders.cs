namespace FireDemo.EditorTools
{
    /// <summary>
    /// Шейдери матеріалів, що створюють білдери. Непрозорі поверхні — URP Simple Lit (Ламберт без PBR):
    /// на Intel HD 5500 він помітно дешевший за Lit (+20…30% FPS), а для low-poly стилю різниці майже не видно.
    /// </summary>
    public static class MaterialShaders
    {
        public const string Lit = "Universal Render Pipeline/Simple Lit";

        /// <summary>Найбільший розмір диму/пилу на екрані (частка висоти): більші клуби впритул — суцільна перезаливка.</summary>
        public const float MaxSmokeScreenSize = 0.25f;
    }
}
