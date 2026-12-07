using System;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// Marks a contract every provider of serves together (<see cref="Provided.All{T}"/>): two or more are what it is for,
    /// so the project doctor (<see cref="Provided.Problems"/>) asks for no choice between them.
    /// </summary>
    [AttributeUsage(AttributeTargets.Interface, Inherited = false)]
    public sealed class TakesAllAttribute : Attribute
    {
    }
}
