import {
  BookPlusIcon,
  ChartColumnIcon,
  DownloadIcon,
  HistoryIcon,
  LibraryIcon,
  MailPlusIcon,
  ScanBarcodeIcon,
  TagsIcon,
  Trash2Icon,
  TriangleAlertIcon,
  UsersIcon,
  type LucideIcon,
} from 'lucide-react'
import { Link, NavLink } from 'react-router'
import { NavUser } from '@/app/shell/NavUser'
import { useCanEdit } from '@/features/auth/hooks/useCanEdit'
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
  useSidebar,
} from '@/components/ui/sidebar'

interface NavItem {
  title: string
  to: string
  icon: LucideIcon
}

const navItems: NavItem[] = [
  { title: 'Library', to: '/', icon: LibraryIcon },
  { title: 'Summary', to: '/summary', icon: ChartColumnIcon },
]

// Pages that change data or export it; Viewers do not see them (docs/SPEC.md 12.4).
const editorItems: NavItem[] = [
  { title: 'Add book', to: '/books/new', icon: BookPlusIcon },
  { title: 'Bulk add', to: '/books/bulk', icon: ScanBarcodeIcon },
  { title: 'Needs attention', to: '/attention', icon: TriangleAlertIcon },
  { title: 'Trash', to: '/trash', icon: Trash2Icon },
  { title: 'Export', to: '/export', icon: DownloadIcon },
]

const adminItems: NavItem[] = [
  { title: 'Users', to: '/admin/users', icon: UsersIcon },
  { title: 'Invitations', to: '/admin/invitations', icon: MailPlusIcon },
  { title: 'Tags', to: '/admin/tags', icon: TagsIcon },
  { title: 'Activity', to: '/admin/activity', icon: HistoryIcon },
]

export function AppSidebar() {
  const canEdit = useCanEdit()
  const isAdmin = useMe().data?.roles.includes('Admin') ?? false
  const closeOnMobile = useCloseSidebarOnMobile()
  return (
    <Sidebar collapsible="icon">
      <SidebarHeader>
        <SidebarMenu>
          <SidebarMenuItem>
            <SidebarMenuButton size="lg" asChild>
              <Link to="/" onClick={closeOnMobile}>
                {/* The small mark from client/public; the "Verso" text beside it names the link. */}
                <img src="/favicon.svg" alt="" className="size-8 shrink-0" />
                <span className="truncate font-heading text-base font-semibold">Verso</span>
              </Link>
            </SidebarMenuButton>
          </SidebarMenuItem>
        </SidebarMenu>
      </SidebarHeader>
      <SidebarContent>
        <NavGroup items={canEdit ? [...navItems, ...editorItems] : navItems} onNavigate={closeOnMobile} />
        {/* Hidden from members; the admin pages and the API check the role as well. */}
        {isAdmin && <NavGroup label="Admin" items={adminItems} onNavigate={closeOnMobile} />}
      </SidebarContent>
      <SidebarFooter>
        <NavUser />
      </SidebarFooter>
      <SidebarRail />
    </Sidebar>
  )
}

// On a phone the sidebar is a slide-over sheet that stays open after a navigation unless told to close.
// Closing in the click handler (an event) is simpler than an effect that watches the location.
function useCloseSidebarOnMobile() {
  const { setOpenMobile } = useSidebar()
  return () => setOpenMobile(false)
}

function NavGroup({
  label,
  items,
  onNavigate,
}: {
  label?: string
  items: NavItem[]
  onNavigate: () => void
}) {
  return (
    <SidebarGroup>
      {label && <SidebarGroupLabel>{label}</SidebarGroupLabel>}
      <SidebarGroupContent>
        <SidebarMenu>
          {items.map((item) => (
            // `key` tells React which list item is which between renders; use a stable value, not the index.
            <SidebarMenuItem key={item.to}>
              <NavLink to={item.to} end onClick={onNavigate}>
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
