namespace Yello.Infrastructure.Persistence;

/// <summary>
/// The request's Membership was removed, or its Space deleted, after the boundary resolved it and before the request
/// wrote its presence. Classified with the reference conflicts, so the pipeline re-resolves and answers the boundary's
/// <c>404</c>; a Membership that still stands is rethrown as a defect.
/// </summary>
public sealed class MembershipLostException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MembershipLostException"/> class.
    /// </summary>
    public MembershipLostException()
        : base("The request's Membership is gone.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MembershipLostException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    public MembershipLostException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MembershipLostException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public MembershipLostException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
