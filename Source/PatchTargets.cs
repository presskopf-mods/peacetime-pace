using System;
using System.Reflection;

namespace OOCSpeedBoost
{
    internal static class PatchTargets
    {
        private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        // Only installation reports a mismatch. A later inspection must leave the log alone.
        internal static MethodInfo Find(Type type, string name, Type returns, bool isStatic, Type[] args,
            MethodInfo patch, out string problem)
        {
            problem = "declaring type missing";
            if (type == null) return null;
            problem = null;
            MethodInfo match = null;
            foreach (MethodInfo method in type.GetMethods(Declared))
            {
                if (method.Name != name) continue;
                if (method.IsGenericMethod || !ParametersMatch(method, args))
                {
                    problem ??= $"no overload with parameters ({string.Join<Type>(", ", args)})";
                    continue;
                }
                if (method.IsStatic != isStatic)
                    problem = isStatic ? "expected static, found instance" : "expected instance, found static";
                else if (method.ReturnType != returns)
                    problem = $"expected return type {returns}, found {method.ReturnType}";
                else
                {
                    if (match != null)
                    {
                        problem = "ambiguous signature";
                        return null;
                    }
                    match = method;
                }
            }
            if (match == null)
            {
                problem ??= "method missing";
                return null;
            }

            foreach (ParameterInfo parameter in patch.GetParameters())
            {
                if (parameter.Name?.StartsWith("___", StringComparison.Ordinal) != true) continue;
                string fieldName = parameter.Name.Substring(3);
                FieldInfo field = type.GetField(fieldName, Declared);
                if (field?.IsStatic == true)
                {
                    problem = $"expected instance field {fieldName}, found static field";
                    return null;
                }
                Type expected = parameter.ParameterType;
                if (expected.IsByRef) expected = expected.GetElementType();
                if (field == null || field.FieldType != expected)
                {
                    problem = $"expected field {fieldName} of type {expected}, found {field?.FieldType.ToString() ?? "no field"}";
                    return null;
                }
            }
            problem = null;
            return match;
        }

        private static bool ParametersMatch(MethodInfo method, Type[] args)
        {
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != args.Length) return false;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].ParameterType != args[i]) return false;
            }
            return true;
        }
    }
}
