using System.Runtime.CompilerServices;
using TrainingHub.Shared.Domain.Errors;

namespace TrainingHub.Shared.Domain.Results;

/// <summary>
/// Represents a result of a computation that can either be successful or result in an error.
/// This class encapsulates the Railway Oriented Programming (ROP) pattern, where computations
/// can be chained together, and errors are propagated without interrupting the flow.
/// </summary>
/// <typeparam name="TValue">The type of the value in case of a successful result.</typeparam>
/// <remarks>
/// Closed for the reason <see cref="Result"/> is: a success and a failure, private to this type, are
/// the whole set, and no other assembly may add a case the matchers do not know (ADR 0101).
/// </remarks>
public closed class Result<TValue>
{
    // Deliberately no IsSuccess/HasErrors and no Value: Match and Switch are the only ways in,
    // so an unchecked failure cannot slip through. HasErrors() used to be the one hole in that
    // rule, and nothing outside the tests went through it.

    /// <summary>
    /// Matches the current result to either a success or failure case, allowing for explicit handling of both outcomes.
    /// This method is central to the ROP pattern, ensuring that both success and error paths are addressed.
    /// </summary>
    /// <typeparam name="TResult">The type of the result after handling the success or failure.</typeparam>
    /// <param name="onSuccess">A function to handle the success case, taking the successful value as a parameter.</param>
    /// <param name="onFailure">A function to handle the failure case, taking the error collection as a parameter.</param>
    /// <returns>The result of either the onSuccess or onFailure function, depending on the current result state.</returns>
    public abstract TResult Match<TResult>(
        Func<TValue, TResult> onSuccess,
        Func<IReadOnlyErrorCollection, TResult> onFailure
    );

    /// <summary>
    /// Matches the current result to either a success or failure case, allowing for explicit handling of both outcomes.
    /// This method is central to the ROP pattern, ensuring that both success and error paths are addressed.
    /// </summary>
    /// <typeparam name="TResult">The type of the result after handling the success or failure.</typeparam>
    /// <param name="onSuccess">A function to handle the success case, taking the successful value as a parameter.</param>
    /// <param name="onFailure">A function to handle the failure case, taking the error collection as a parameter.</param>
    /// <returns>A Task whose result is the result of either the onSuccess or onFailure function, depending on the current result state.</returns>
    public abstract ValueTask<TResult> MatchAsync<TResult>(
        Func<TValue, ValueTask<TResult>> onSuccess,
        Func<IReadOnlyErrorCollection, ValueTask<TResult>> onFailure);

    /// <summary>
    /// Executes one of the provided actions based on whether the result is a success or a failure.
    /// </summary>
    /// <param name="onSuccess">An action to execute if the result is a success.</param>
    /// <param name="onFailure">An action to execute if the result is a failure.</param>
    public abstract void Switch(
        Action<TValue> onSuccess,
        Action<IReadOnlyErrorCollection> onFailure);

    /// <summary>
    /// Executes the provided action with the success value if the result is a success,
    /// then returns the same result. Useful for side-effects without breaking the fluent chain.
    /// Unlike <see cref="Bind{TNewValue}"/>, this method does not short-circuit on failure.
    /// </summary>
    /// <param name="onSuccess">An action to execute with the success value.</param>
    /// <returns>The current result instance, enabling fluent chaining.</returns>
    public Result<TValue> Tap(Action<TValue> onSuccess)
    {
        Switch(onSuccess, _ => { });
        return this;
    }

    /// <summary>
    /// Executes the provided action if the result is a failure, then returns the same result.
    /// Useful for accumulating errors from multiple results without breaking the fluent chain.
    /// Unlike <see cref="Bind{TNewValue}"/>, this method does not short-circuit on failure.
    /// </summary>
    /// <param name="onFailure">An action to execute with the error collection.</param>
    /// <returns>The current result instance, enabling fluent chaining.</returns>
    public Result<TValue> TapError(Action<IReadOnlyErrorCollection> onFailure)
    {
        Switch(_ => { }, onFailure);
        return this;
    }

    /// <summary>
    /// Executes one of the provided asynchronous actions based on whether the result is a success or a failure.
    /// </summary>
    /// <param name="onSuccess">An asynchronous action to execute if the result is a success.</param>
    /// <param name="onFailure">An asynchronous action to execute if the result is a failure.</param>
    /// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
    public abstract ValueTask SwitchAsync(
        Func<TValue, ValueTask> onSuccess,
        Func<IReadOnlyErrorCollection, ValueTask> onFailure);

    /// <summary>
    /// Chains computations by applying the provided function to the successful value.
    /// If the current result is a failure, the computation is skipped, and the error is propagated.
    /// </summary>
    /// <typeparam name="TNewValue">The type of the result of the new computation.</typeparam>
    /// <param name="func">A function to apply to the successful value, producing a new result.</param>
    /// <returns>A new result, which can be either a success or failure, based on the provided function and the current result state.</returns>
    public abstract Result<TNewValue> Bind<TNewValue>(Func<TValue, Result<TNewValue>> func);

    /// <summary>
    /// Chains computations by applying the provided function to the successful value.
    /// If the current result is a failure, the computation is skipped, and the error is propagated.
    /// </summary>
    /// <typeparam name="TNewValue">The type of the result of the new computation.</typeparam>
    /// <param name="func">A function to apply to the successful value, producing a new result.</param>
    /// <returns>A <see cref="ValueTask"/> whose result contains new result, which can be either a success or failure, based on the provided function and the current result state.</returns>
    public abstract ValueTask<Result<TNewValue>> BindAsync<TNewValue>(Func<TValue, ValueTask<Result<TNewValue>>> func);

    /// <summary>
    /// Creates a new instance of the <see cref="Result{TValue}"/> class that represents a successful computation.
    /// </summary>
    /// <typeparam name="T">The type of the successful result value.</typeparam>
    /// <param name="value">The value that resulted from the successful computation.</param>
    /// <returns>A new instance of the <see cref="Result{TValue}"/> class that represents a successful computation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Result<T> Success<T>(T value) => new Result<T>.SuccessResult(value);

    /// <summary>
    /// Creates a new instance of the <see cref="Task"/> class that represents a successful computation.
    /// </summary>
    /// <typeparam name="T">The type of the successful result value.</typeparam>
    /// <param name="value">The value that resulted from the successful computation.</param>
    /// <returns>A new instance of the <see cref="Task"/> class that represents a successful computation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<Result<T>> SuccessAsync<T>(T value) => Task.FromResult(Success(value));

    /// <summary>
    /// Creates a new instance of the <see cref="Result{TValue}"/> class that represents a failed computation.
    /// </summary>
    /// <param name="error">The error collection that resulted from the failed computation.</param>
    /// <returns>A new instance of the <see cref="Result{TValue}"/> class that represents a failed computation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Result<TValue> Failure(IReadOnlyErrorCollection error) =>
        new FailureResult(error);

    /// <summary>
    /// Creates a new instance of the <see cref="Result{TValue}"/> class that represents a failed computation.
    /// </summary>
    /// <param name="error">The error that resulted from the failed computation.</param>
    /// <returns>A new instance of the <see cref="Result{TValue}"/> class that represents a failed computation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Result<TValue> Failure(Error error) => new FailureResult(error);

    /// <summary>
    /// Creates a new instance of the <see cref="Result{TValue}"/> class that represents a failed computation.
    /// </summary>
    /// <param name="errorCode">The error code that resulted from the failed computation.</param>
    /// <param name="errorMessage">The error message that resulted from the failed computation.</param>
    /// <returns>A new instance of the <see cref="Result{TValue}"/> class that represents a failed computation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Result<TValue> Failure(ErrorCode errorCode, string errorMessage)
        => Failure(new Error(errorCode, errorMessage));

    /// <summary>
    /// Creates a new instance of the <see cref="Task"/> class that represents a failed computation.
    /// </summary>
    /// <param name="errors">The error collection that resulted from the failed computation.</param>
    /// <returns>A new instance of the <see cref="Task"/> class that represents a failed computation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<Result<TValue>> FailureAsync(IReadOnlyErrorCollection errors) =>
        ValueTask.FromResult(Failure(errors));

    /// <summary>
    /// Creates a new instance of the <see cref="Task"/> class that represents a failed computation.
    /// </summary>
    /// <param name="error">The error that resulted from the failed computation.</param>
    /// <returns>A new instance of the <see cref="Task"/> class that represents a failed computation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<Result<TValue>> FailureAsync(Error error) =>
        ValueTask.FromResult(Failure(error));

    /// <summary>
    /// Creates a new instance of the <see cref="Task"/> class that represents a failed computation.
    /// </summary>
    /// <param name="errorCode">The error code that resulted from the failed computation.</param>
    /// <param name="errorMessage">The error message that resulted from the failed computation.</param>
    /// <returns>A new instance of the <see cref="Task"/> class that represents a failed computation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<Result<TValue>> FailureAsync(ErrorCode errorCode, string errorMessage) =>
        Task.FromResult(Failure(new Error(errorCode, errorMessage)));

    private sealed class SuccessResult(TValue value) : Result<TValue>
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override TResult Match<TResult>(
            Func<TValue, TResult> onSuccess,
            Func<IReadOnlyErrorCollection, TResult> onFailure
        ) => onSuccess(value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override ValueTask<TResult> MatchAsync<TResult>(
            Func<TValue, ValueTask<TResult>> onSuccess,
            Func<IReadOnlyErrorCollection, ValueTask<TResult>> onFailure
        ) => onSuccess(value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void Switch(Action<TValue> onSuccess, Action<IReadOnlyErrorCollection> onFailure)
            => onSuccess(value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override ValueTask SwitchAsync(Func<TValue, ValueTask> onSuccess, Func<IReadOnlyErrorCollection, ValueTask> onFailure)
            => onSuccess(value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override Result<TNewValue> Bind<TNewValue>(Func<TValue, Result<TNewValue>> func)
            => func(value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override ValueTask<Result<TNewValue>> BindAsync<TNewValue>(
            Func<TValue, ValueTask<Result<TNewValue>>> func)
        {
            return func(value);
        }
    }

    private sealed class FailureResult : Result<TValue>
    {
        private readonly IReadOnlyErrorCollection _error;

        public FailureResult(Error error)
        {
            _error = new ErrorCollection([error]);
        }

        public FailureResult(IReadOnlyErrorCollection error)
        {
            _error = error;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override TResult Match<TResult>(
            Func<TValue, TResult> onSuccess,
            Func<IReadOnlyErrorCollection, TResult> onFailure
        ) => onFailure(_error);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void Switch(Action<TValue> onSuccess, Action<IReadOnlyErrorCollection> onFailure)
            => onFailure(_error);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override Result<TNewValue> Bind<TNewValue>(Func<TValue, Result<TNewValue>> func)
            => Result<TNewValue>.Failure(_error);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override ValueTask<Result<TNewValue>> BindAsync<TNewValue>(
            Func<TValue, ValueTask<Result<TNewValue>>> func)
            => ValueTask.FromResult(Result<TNewValue>.Failure(_error));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override ValueTask<TResult> MatchAsync<TResult>(
            Func<TValue, ValueTask<TResult>> onSuccess,
            Func<IReadOnlyErrorCollection, ValueTask<TResult>> onFailure)
            => onFailure(_error);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override ValueTask SwitchAsync(Func<TValue, ValueTask> onSuccess, Func<IReadOnlyErrorCollection, ValueTask> onFailure)
            => onFailure(_error);
    }
}
