using System.Diagnostics;
using UnityEngine;

public static class DLog
{
    [Conditional("UNITY_EDITOR")]
    public static void Log(object message) => UnityEngine.Debug.Log(message);

    [Conditional("UNITY_EDITOR")]
    public static void Log(object message, Object context) => UnityEngine.Debug.Log(message, context);

    [Conditional("UNITY_EDITOR")]
    public static void LogWarning(object message) => UnityEngine.Debug.LogWarning(message);

    [Conditional("UNITY_EDITOR")]
    public static void LogWarning(object message, Object context) => UnityEngine.Debug.LogWarning(message, context);

    [Conditional("UNITY_EDITOR")]
    public static void LogError(object message) => UnityEngine.Debug.LogError(message);

    [Conditional("UNITY_EDITOR")]
    public static void LogError(object message, Object context) => UnityEngine.Debug.LogError(message, context);

    [Conditional("UNITY_EDITOR")]
    public static void LogException(System.Exception exception) => UnityEngine.Debug.LogException(exception);

    [Conditional("UNITY_EDITOR")]
    public static void LogException(System.Exception exception, Object context) => UnityEngine.Debug.LogException(exception, context);

    [Conditional("UNITY_EDITOR")]
    public static void LogFormat(string format, params object[] args) => UnityEngine.Debug.LogFormat(format, args);

    [Conditional("UNITY_EDITOR")]
    public static void LogWarningFormat(string format, params object[] args) => UnityEngine.Debug.LogWarningFormat(format, args);

    [Conditional("UNITY_EDITOR")]
    public static void LogErrorFormat(string format, params object[] args) => UnityEngine.Debug.LogErrorFormat(format, args);

    [Conditional("UNITY_EDITOR")]
    public static void Assert(bool condition) => UnityEngine.Debug.Assert(condition);

    [Conditional("UNITY_EDITOR")]
    public static void Assert(bool condition, object message) => UnityEngine.Debug.Assert(condition, message);
}
