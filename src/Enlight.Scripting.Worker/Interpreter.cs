using Enlight.Scripting.Hosting;
using Jint;
using Jint.Native;
using Jint.Runtime;
using Jint.Runtime.Interop;

/// <summary>
/// Runs one registered function of one module in a new interpreter. The code sees only the object of the
/// prelude, which reaches the host through one call. No .NET type is reachable from it.
/// </summary>
internal static class Interpreter
{
    private const string Prelude = """
        "use strict";
        (function (send) {
          const call = (method, ...args) => {
            const answer = JSON.parse(send(method, JSON.stringify(args)));
            if (answer.error) { throw new Error(answer.error); }
            return JSON.parse(answer.value);
          };
          const registry = new Map();
          const register = (kind) => (id, handler) => { registry.set(kind + " " + id, handler); };
          globalThis.enlight = Object.freeze({
            command: register("command"),
            validator: register("validator"),
            activity: register("activity"),
            listener: register("listener"),
            course: Object.freeze({ outline: () => call("course.outline") }),
            ui: Object.freeze({ notify: (text) => call("ui.notify", text) }),
          });
          return (kind, id, argument) => {
            const handler = registry.get(kind + " " + id);
            if (typeof handler !== "function") { throw new Error("The module has no " + kind + " " + id + "."); }
            return JSON.stringify(handler(JSON.parse(argument)) ?? null);
          };
        })
        """;

    /// <param name="send">Takes a method and its arguments and returns the reply as JSON.</param>
    public static WorkerMessage Run(ModuleRequest request, Func<string, string, string> send)
    {
        static WorkerMessage Done(string? json = null, string? error = null) =>
            new(ModuleProtocol.Version, "done", Json: json, Error: error);
        try
        {
            using var engine = new Engine(options => options
                .Strict()
                .MaxStatements(request.Statements)
                .LimitMemory(request.Memory)
                .LimitRecursion(request.Recursion));
            var bridge = new ClrFunction(engine, "send", (_, args) =>
                new JsString(send(args[0].ToString(), args[1].ToString())));
            var invoke = engine.Invoke(engine.Evaluate(Prelude), bridge);
            engine.Execute(request.Code, request.FileName);
            var result = engine.Invoke(invoke, request.Kind, request.Id, request.Argument);
            return Done(result.AsString());
        }
        catch (JavaScriptException error)
        {
            return Done(error: Line(error.Message));
        }
        catch (StatementsCountOverflowException)
        {
            return Done(error: "The module ran too many statements.");
        }
        catch (MemoryLimitExceededException)
        {
            return Done(error: "The module used too much memory.");
        }
        catch (RecursionDepthOverflowException)
        {
            return Done(error: "The module called itself too deeply.");
        }
        catch (Exception error)
        {
            return Done(error: Line(error.Message));
        }
    }

    private static string Line(string message) => message.Length <= 500 ? message : message[..500];
}
