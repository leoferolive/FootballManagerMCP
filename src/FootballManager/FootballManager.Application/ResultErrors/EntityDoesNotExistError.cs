using FluentResults;

namespace FootballManager.Application.ResultErrors;

/// <summary>The thing asked for doesn't exist; the message says what to ask for instead.</summary>
public class EntityDoesNotExistError(string message) : Error(message) { }
