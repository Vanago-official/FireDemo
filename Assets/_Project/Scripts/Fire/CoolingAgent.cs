namespace FireDemo.Fire
{
    /// <summary>Чим гасять: від цього залежить, чи гасне гравець, що горить (пісок — ні).</summary>
    public enum CoolingAgent : byte
    {
        Water,
        /// <summary>Порошок — зараз жоден інструмент його не дає (порошковий вогнегасник став пінним).</summary>
        Powder,
        Sand,
        /// <summary>Піна (пінний вогнегасник): накриває вогонь, клітинка під нею довго не займається.</summary>
        Foam,
    }
}
