using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using NewLife.Cube;
using NewLife.Cube.Membership;
using NewLife.Log;
using XCode;
using XCode.Membership;

namespace NewLife.ChatAI.Helpers;

/// <summary>后台菜单一次性迁移。把旧区域下的控制器菜单迁移到新区域，并复制角色权限</summary>
/// <remarks>
/// Cube 的菜单扫描只增不删：控制器换区域后，旧菜单行仍会保留。
/// 本迁移在应用启动时执行一次，按“控制器简单名”找到新菜单，复制旧菜单上的角色权限后删除旧行；
/// 找不到当前控制器的历史菜单一并清理。迁移结果写入字典参数，避免重复执行。
/// </remarks>
public static class MenuMigration
{
    /// <summary>执行迁移</summary>
    /// <param name="assembly">包含区域控制器的程序集</param>
    /// <param name="marker">迁移标记名。结构再次调整时使用新标记</param>
    public static void Run(Assembly assembly, String marker)
    {
        if (assembly == null || marker.IsNullOrEmpty()) return;

        try
        {
            var param = Parameter.GetOrAdd(0, "MenuMigration", marker);
            if (param.Value == "1") return;

            var factory = ManageProvider.Menu;
            if (factory == null) return;

            var areas = GetAreas(assembly);
            if (areas.Length == 0) return;

            // 先同步扫描当前程序集所有区域，确保新菜单已经建好
            var scanFailed = false;
            foreach (var area in areas)
            {
                try
                {
                    MenuHelper.ScanController(factory, area.Name.TrimSuffix("Area"), area);
                }
                catch (Exception ex)
                {
                    scanFailed = true;
                    XTrace.WriteException(ex);
                }
            }
            if (scanFailed)
            {
                XTrace.WriteLine("Menu migration [{0}] postponed because area scan failed.", marker);
                return;
            }

            // 当前区域控制器：全名与简单名两套索引，兼容控制器换区域后全名变化
            var byFullName = new Dictionary<String, Type>(StringComparer.OrdinalIgnoreCase);
            var byName = new Dictionary<String, Type>(StringComparer.OrdinalIgnoreCase);
            foreach (var type in GetTypes(assembly))
            {
                if (type.IsAbstract || !typeof(ControllerBase).IsAssignableFrom(type)) continue;
                if (type.GetCustomAttribute<AreaBase>() == null) continue;

                if (!type.FullName.IsNullOrEmpty()) byFullName[type.FullName!] = type;
                byName.TryAdd(type.Name, type);
            }
            if (byFullName.Count == 0) return;

            // 应用命名空间，例如 NewLife.StarChat
            var ns = areas[0].Namespace;
            if (ns.IsNullOrEmpty()) return;

            var p = ns.IndexOf(".Areas.", StringComparison.OrdinalIgnoreCase);
            var appNs = p > 0 ? ns[..p] : ns;
            var areaPrefix = appNs + ".Areas.";

            Menu.Meta.Session.ClearCache(nameof(MenuMigration), true);
            Menu.Meta.Cache.Clear(nameof(MenuMigration), true);
            var menus = Menu.FindAll().ToList();
            var roots = menus.Where(e => IsAreaRoot(e, areaPrefix)).ToList();
            var rootById = roots.ToDictionary(e => e.Id);
            var changed = 0;

            var roles = Role.FindAll().ToList();
            var roleChanged = false;

            foreach (var menu in menus)
            {
                if (menu.FullName.IsNullOrEmpty()) continue;
                if (!menu.FullName.EndsWith("Controller", StringComparison.OrdinalIgnoreCase)) continue;

                // 只处理本应用区域下的自动生成菜单，避免误伤 Admin/Cube 或手工菜单
                if (!rootById.ContainsKey(menu.ParentId)) continue;

                if (!byFullName.TryGetValue(menu.FullName, out var type))
                {
                    var name = menu.FullName[(menu.FullName.LastIndexOf('.') + 1)..];
                    byName.TryGetValue(name, out type);
                }

                if (type == null)
                {
                    // 控制器已删除，清掉历史菜单
                    menu.Delete();
                    changed++;
                    continue;
                }

                var area = type.GetCustomAttribute<AreaBase>();
                if (area == null) continue;

                var url = GetMenuUrl(type);
                if (url == null) continue;

                var rootFullName = area.GetType().Namespace + ".Controllers";
                var root = roots.FirstOrDefault(e => e.FullName.EqualIgnoreCase(rootFullName));
                if (root == null) continue;

                if (menu.ParentId == root.Id)
                {
                    if (!menu.Url.EqualIgnoreCase(url))
                    {
                        menu.Url = url;
                        menu.Update();
                        changed++;
                    }
                    continue;
                }

                var name2 = type.Name.TrimSuffix("Controller");
                var target = menus.FirstOrDefault(e => e.Id != menu.Id && e.ParentId == root.Id && e.Name.EqualIgnoreCase(name2));
                if (target == null) continue;

                foreach (var role in roles)
                {
                    var flags = role.Get(menu.Id);
                    if (flags != PermissionFlags.None)
                    {
                        role.Set(target.Id, flags);
                        roleChanged = true;
                    }
                }

                menu.Delete();
                changed++;
            }

            // 控制器菜单的排序与可见性以 [Menu] 特性为准，修正历史行
            Menu.Meta.Session.ClearCache(nameof(MenuMigration), true);
            Menu.Meta.Cache.Clear(nameof(MenuMigration), true);
            foreach (var menu in Menu.FindAll())
            {
                if (menu.FullName.IsNullOrEmpty()) continue;
                if (!byFullName.TryGetValue(menu.FullName, out var type)) continue;

                var att = type.GetCustomAttribute<MenuAttribute>();
                if (att == null) continue;

                var dirty = false;
                if (menu.Sort != att.Order) { menu.Sort = att.Order; dirty = true; }
                if (menu.Visible != att.Visible) { menu.Visible = att.Visible; dirty = true; }
                if (!att.Icon.IsNullOrEmpty() && menu.Icon != att.Icon) { menu.Icon = att.Icon; dirty = true; }
                if (dirty) menu.Update();
            }

            // 根菜单排序与图标以区域类上的 Menu 特性为准
            foreach (var area in areas)
            {
                var root = roots.FirstOrDefault(e => e.FullName.EqualIgnoreCase(area.Namespace + ".Controllers"));
                if (root == null) continue;

                var att = area.GetCustomAttribute<MenuAttribute>();
                if (att == null) continue;

                var dirty = false;
                if (root.Sort != att.Order) { root.Sort = att.Order; dirty = true; }
                if (!att.Icon.IsNullOrEmpty() && root.Icon != att.Icon) { root.Icon = att.Icon; dirty = true; }
                if (dirty) root.Update();
            }

            // 清理已经没有子菜单的区域根
            foreach (var root in roots)
            {
                if (Menu.FindAllByParentId(root.Id).Count == 0) root.Delete();
            }

            if (roleChanged)
            {
                foreach (var role in roles) role.Save();
                Role.Meta.Cache.Clear(nameof(MenuMigration), true);
            }

            Menu.Meta.Session.ClearCache(nameof(MenuMigration), true);
            Role.CheckRole();

            param.Value = "1";
            param.Save();

            XTrace.WriteLine("Menu migration [{0}] completed. Changed {1} menus.", marker, changed);
        }
        catch (Exception ex)
        {
            // 迁移失败不能阻止应用启动，下次启动会重试
            XTrace.WriteException(ex);
        }
    }

    /// <summary>判断是否为本应用的区域根菜单</summary>
    static Boolean IsAreaRoot(Menu menu, String areaPrefix) =>
        !menu.FullName.IsNullOrEmpty() &&
        menu.FullName.EndsWith(".Controllers", StringComparison.OrdinalIgnoreCase) &&
        menu.FullName.StartsWith(areaPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>获取控制器对应的菜单地址。没有区域特性时返回 null</summary>
    /// <param name="controller">控制器类型</param>
    /// <returns></returns>
    internal static String? GetMenuUrl(Type controller)
    {
        var area = controller.GetCustomAttribute<AreaBase>();
        if (area == null) return null;

        return "/" + area.GetType().Name.TrimSuffix("Area") + "/" + controller.Name.TrimSuffix("Controller");
    }

    /// <summary>获取程序集中的区域类型</summary>
    static Type[] GetAreas(Assembly assembly) =>
        GetTypes(assembly)
            .Where(e => !e.IsAbstract && typeof(AreaBase).IsAssignableFrom(e) && e != typeof(AreaBase))
            .ToArray();

    /// <summary>安全获取程序集类型。局部加载失败时返回可加载的类型</summary>
    static Type[] GetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(e => e != null).Cast<Type>().ToArray();
        }
    }
}
