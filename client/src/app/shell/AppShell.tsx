import { Outlet } from 'react-router'
import { AppSidebar } from '@/app/shell/AppSidebar'
import { Attribution } from '@/features/about/components/Attribution'
import { Separator } from '@/components/ui/separator'
import { SidebarInset, SidebarProvider, SidebarTrigger } from '@/components/ui/sidebar'

/**
 * The signed-in layout, from the shadcn sidebar-07 block: a sidebar that collapses to icons (Ctrl/Cmd+B),
 * and the current page in <Outlet />.
 */
export function AppShell() {
  return (
    <SidebarProvider>
      <AppSidebar />
      <SidebarInset>
        <header className="flex h-12 shrink-0 items-center gap-2 border-b px-4">
          <SidebarTrigger className="-ml-1" />
          <Separator orientation="vertical" className="mr-2 data-[orientation=vertical]:h-4" />
          <span className="font-heading font-semibold">Verso</span>
        </header>
        <div className="flex-1 p-4 md:p-6">
          <Outlet />
        </div>
        <footer className="border-t px-4 py-3 md:px-6">
          <Attribution />
        </footer>
      </SidebarInset>
    </SidebarProvider>
  )
}
