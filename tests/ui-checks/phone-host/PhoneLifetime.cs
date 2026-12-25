using System.Reflection;

namespace PhoneHost.Testing;

public class PhoneLifetime : DispatchProxy
{
    private object? _view;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod?.Name == "set_MainView")
        {
            _view = args![0];
            return null;
        }

        return targetMethod?.Name == "get_MainView" ? _view : null;
    }
}
