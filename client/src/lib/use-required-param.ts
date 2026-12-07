import { useParams } from 'react-router'

/**
 * Reads a path parameter (":copyId" in "/books/:copyId") that the route always provides. useParams types
 * every parameter as possibly undefined, since TypeScript cannot see the route table; this checks once.
 */
export function useRequiredParam(name: string): string {
  const value = useParams()[name]
  if (!value) throw new Error(`The route has no "${name}" parameter.`)
  return value
}
