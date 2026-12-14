import {
  BookOpenIcon,
  BookPlusIcon,
  ChartColumnIcon,
  DownloadIcon,
  LibraryIcon,
  MailPlusIcon,
  ScanBarcodeIcon,
  UsersIcon,
  type LucideIcon,
} from 'lucide-react'
import { Link, NavLink } from 'react-router'
import { NavUser } from '@/app/shell/NavUser'
import { useMe } from '@/features/auth/hooks/useMe'
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupContent,
  SidebarGroupLabel,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarRail,
} from '@/components/ui/sidebar'

interface NavItem {
  title: string
  to: string
  icon: LucideIcon
}

const navItems: NavItem[] = [
  { title: 'Library', to: '/', icon: LibraryIcon },
  { title: 'Summary', to: '/summary', icon: ChartColumnIcon },
  { title: 'Add book', to: '/books/new', icon: BookPlusIcon },
  { title: 'Bulk add', to: '/books/bulk', icon: ScanBarcodeIcon },
  { title: 'Export', to: '/export', icon: DownloadIcon },
]

const adminItems: NavItem[] = [
  { title: 'Users', to: '/admin/users', icon: UsersIcon },
  { title: 'Invitations', to: '/admin/invitations', icon: MailPlusIcon },
]

export function AppSidebar() {
  const isAdmin = useMe().data?.roles.includes('Admin') ?? false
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
        <NavGroup items={navItems} />
        {/* Hidden from members; the admin pages and the API check the role as well. */}
        {isAdmin && <NavGroup label="Admin" items={adminItems} />}
      </SidebarContent>
      <SidebarFooter>
        <NavUser />
      </SidebarFooter>
      <SidebarRail />
    </Sidebar>
  )
}

function NavGroup({ label, items }: { label?: string; items: NavItem[] }) {
  return (
    <SidebarGroup>
      {label && <SidebarGroupLabel>{label}</SidebarGroupLabel>}
      <SidebarGroupContent>
        <SidebarMenu>
          {items.map((item) => (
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
  )
}
