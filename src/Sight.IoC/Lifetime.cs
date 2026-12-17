namespace Sight.IoC;

/// <summary>
/// Describe how long a service instance created by the container is kept
/// </summary>
public enum Lifetime
{
    /// <summary>
    /// A new instance is created for each resolution
    /// </summary>
    Transient = 0,

    /// <summary>
    /// A single instance is created, atomically, on first resolution and shared by all resolutions
    /// </summary>
    Singleton = 1
}
