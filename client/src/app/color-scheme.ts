/**
 * Dark mode: the theme variables in styles/index.css switch when <html> has the "dark" class.
 * For now we follow the operating system setting. A user toggle arrives with the app shell.
 *
 * This runs once at startup, outside React: it only syncs a browser API (matchMedia) with the DOM,
 * so it does not need to be a component or a hook.
 */
export function followSystemColorScheme(): void {
  const query = window.matchMedia('(prefers-color-scheme: dark)')
  const apply = () => document.documentElement.classList.toggle('dark', query.matches)
  apply()
  query.addEventListener('change', apply)
}
