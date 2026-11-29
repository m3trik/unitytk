namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>What a wrong answer to a question does (<see cref="TaskSettings.wrong"/>).</summary>
    public enum WrongAnswer
    {
        /// <summary>It is marked wrong, its reply is said, and the user tries again unaided.</summary>
        Retry = 0,
        /// <summary>It is marked wrong, its reply is said, and the right answer is marked: the user sees it, and selects it to go on.</summary>
        Reveal = 1,
    }
}
