using UnityEditor;

namespace Bunker.EditorTools
{
    /// <summary>
    /// Включает автозапуск локального HTTP-сервера MCP for Unity (http://127.0.0.1:8080/mcp),
    /// чтобы Claude Code мог управлять редактором без ручного «Start Server» в окне пакета.
    /// Срабатывает один раз на машину: если настройку уже кто-то менял (в окне MCP for Unity), её не трогаем.
    /// </summary>
    [InitializeOnLoad]
    static class McpAutoStart
    {
        const string AutoStartKey = "MCPForUnity.AutoStartOnLoad";
        const string HttpKey = "MCPForUnity.UseHttpTransport";

        static McpAutoStart()
        {
            if (EditorPrefs.HasKey(AutoStartKey)) return;
            EditorPrefs.SetBool(AutoStartKey, true);
            if (!EditorPrefs.HasKey(HttpKey)) EditorPrefs.SetBool(HttpKey, true);
            // Настройка читается при загрузке домена — перезагружаем скрипты, чтобы сервер поднялся сразу.
            EditorApplication.delayCall += EditorUtility.RequestScriptReload;
        }
    }
}
