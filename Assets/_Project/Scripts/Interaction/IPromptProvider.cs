namespace FireDemo.Interaction
{
    /// <summary>
    /// Компонент гравця з власною підказкою під прицілом (напр. «Hold LMB — Grab hose»).
    /// <see cref="PlayerInteractor"/> додає її до своєї <c>TargetPrompt</c> — так фічі показують підказки без правок ядра.
    /// </summary>
    public interface IPromptProvider
    {
        /// <summary>Підказка для власника, або порожньо.</summary>
        string Prompt { get; }
    }
}
