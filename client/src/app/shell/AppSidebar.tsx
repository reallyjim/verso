import { BookOpenIcon, BookPlusIcon, DownloadIcon, LibraryIcon, ScanBarcodeIcon } from 'lucide-react'
import { Link, NavLink } from 'react-router'
import { NavUser } from '@/app/shell/NavUser'
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupContent,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarRail,
} from '@/components/ui/sidebar'

// Pages are added here as their slices are built (Admin is next).
const navItems = [
  { title: 'Library', to: '/', icon: LibraryIcon },
  { title: 'Add book', to: '/books/new', icon: BookPlusIcon },
  { title: 'Bulk add', to: '/books/bulk', icon: ScanBarcodeIcon },
  { title: 'Export', to: '/export', icon: DownloadIcon },
]

export function AppSidebar() {
  return (
    <Sidebar collapsible="icon">
      <SidebarHeader>
        <SidebarMenu>
          <SidebarMenuItem>
            <SidebarMenuButton size="lg" asChild>
              <Link to="/">
                <div className="flex aspect-square size-8 items-center justify-center rounded-lg bg-sidebar-primary text-sidebar-primary-foreground">
                  <BookOpenIcon className="size-4" aria-hidden="true" />
                </div>
                <span className="truncate font-heading text-base font-semibold">Verso</span>
              </Link>
            </SidebarMenuButton>
          </SidebarMenuItem>
        </SidebarMenu>
      </SidebarHeader>
      <SidebarContent>
        <SidebarGroup>
          <SidebarGroupContent>
            <SidebarMenu>
              {navItems.map((item) => (
                // `key` tells React which list item is which between renders; use a stable value, not the index.
                <SidebarMenuItem key={item.to}>
                  <NavLink to={item.to} end>
                    {/* NavLink passes isActive to its child function, so the current page is highlighted. */}
                    {({ isActive }) => (
                      <SidebarMenuButton asChild isActive={isActive} tooltip={item.title}>
                        <span aria-current={isActive ? 'page' : undefined}>
                          <item.icon aria-hidden="true" />
                          <span>{item.title}</span>
                        </span>
                      </SidebarMenuButton>
                    )}
                  </NavLink>
                </SidebarMenuItem>
              ))}
            </SidebarMenu>
          </SidebarGroupContent>
        </SidebarGroup>
      </SidebarContent>
      <SidebarFooter>
        <NavUser />
      </SidebarFooter>
      <SidebarRail />
    </Sidebar>
  )
}
