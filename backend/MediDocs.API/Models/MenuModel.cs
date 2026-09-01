using System.Data;

namespace MediDocs.API.Models
{
    public class MenuModel
    {
        public int menu_order;
        public string? menu_name;
        public string? menu_icon;
        public string? menu_url;
        public string? menu_selected;
        public List<SubMenuModel>? sub_menus;
    }

    public class SubMenuModel
    {
        public int sub_menu_order;
        public string? sub_menu_name;
        public string? sub_menu_url;
        public string? sub_menu_selected;
    }

    public class MenuHandler
    {
        private DBHandler dbhandler;

        public MenuHandler(DBHandler mydbhandler)
        {
            dbhandler = mydbhandler;
        }

        // Mirrors RizikiAPI's MenuHandler.GetMenu: role_id (profile_id) drives
        // which menu rows get_menu returns via the menu_access table.
        public IList<MenuModel> GetMenu(int profile_id, string pageaccessed)
        {
            DataTable menudata = dbhandler.GetMenuData(profile_id, "main", "");
            List<MenuModel> menulist = new List<MenuModel>();

            if (menudata.Rows.Count > 0)
            {
                for (int i = 0; i <= menudata.Rows.Count - 1; i++)
                {
                    MenuModel menu = new MenuModel
                    {
                        menu_order = Convert.ToInt32(menudata.Rows[i]["menu_order"]?.ToString()),
                        menu_name = menudata.Rows[i]["main_menu_name"].ToString(),
                        menu_icon = menudata.Rows[i]["menu_icon"]?.ToString() ?? ""
                    };

                    DataTable submenudata = dbhandler.GetMenuData(profile_id, "sub", menudata.Rows[i]["main_menu_name"].ToString() ?? "");
                    List<SubMenuModel> submenulist = new List<SubMenuModel>();

                    if (submenudata.Rows.Count > 0)
                    {
                        for (int j = 0; j <= submenudata.Rows.Count - 1; j++)
                        {
                            SubMenuModel submenu = new SubMenuModel
                            {
                                sub_menu_order = Convert.ToInt32(submenudata.Rows[j]["sub_menu_order"]?.ToString()),
                                sub_menu_name = submenudata.Rows[j]["sub_menu_name"].ToString(),
                                sub_menu_url = submenudata.Rows[j]["page_url"].ToString()
                            };

                            if (pageaccessed == submenu.sub_menu_url?.Replace("~", ""))
                            {
                                submenu.sub_menu_selected = "active";
                                menu.menu_selected = "active";
                            }

                            submenulist.Add(submenu);
                        }
                        menu.menu_url = "#";
                        menu.sub_menus = submenulist;
                    }
                    else
                    {
                        menu.menu_url = dbhandler.GetMenuUrl(profile_id, menu.menu_name ?? "");

                        if (pageaccessed == menu.menu_url?.Replace("~", ""))
                            menu.menu_selected = "active";
                    }

                    menulist.Add(menu);
                }
            }

            return menulist;
        }
    }
}