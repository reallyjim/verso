import { useQuery } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'

/** Which book data sources this installation uses (GET /api/about), for the attribution in the footer. */
export function useAbout() {
  return useQuery({
    queryKey: ['about'],
    queryFn: () => unwrap(api.GET('/api/about')),
    // It only changes when the server's configuration does.
    staleTime: Infinity,
  })
}
