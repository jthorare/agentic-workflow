namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The answer of PUT /app/push: whether this computer can send to the address it stored. A yes or a no and nothing else, so that no path or id of this computer
/// reaches the device. A phone that reads nothing takes the 200 as done; an older Sindri answers 204, which says nothing about it.
/// </summary>
/// <param name="CanSend">False when this computer has no usable Apple key.</param>
internal sealed record PushAnswerBody(bool CanSend);
