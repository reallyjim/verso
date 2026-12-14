import { ScanBarcodeIcon } from 'lucide-react'
import { useState, type Ref } from 'react'
import { Input } from '@/components/ui/input'

interface ScanInputProps {
  /** The page keeps this input focused between scans (docs/SPEC.md 8.5.2), so it holds the ref. */
  inputRef: Ref<HTMLInputElement>
  /** Called with the raw text when Enter is pressed: what a scanner or the user typed. */
  onScan: (raw: string) => void
}

/**
 * Where scans arrive. A handheld scanner in keyboard (HID) mode "types" the digits and presses Enter, so a
 * scan is exactly what a person typing an ISBN and pressing Enter does: an ordinary controlled input and a
 * form submit handle both, with no global key listeners.
 */
export function ScanInput({ inputRef, onScan }: ScanInputProps) {
  const [value, setValue] = useState('')

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault() // stay on the page
        onScan(value)
        setValue('') // ready for the next scan
      }}
      className="flex flex-col gap-2"
    >
      <label htmlFor="scan-input" className="text-sm font-medium">
        Scan or type an ISBN
      </label>
      <div className="relative">
        <ScanBarcodeIcon
          aria-hidden="true"
          className="pointer-events-none absolute top-1/2 left-3 size-5 -translate-y-1/2 text-muted-foreground"
        />
        <Input
          id="scan-input"
          ref={inputRef}
          value={value}
          onChange={(event) => setValue(event.target.value)}
          // Focused on arrival, so the first scan lands here (8.5.2).
          autoFocus
          autoComplete="off"
          // Not "numeric": an ISBN-10's check digit can be an X, which a phone's number pad does not have.
          inputMode="text"
          autoCapitalize="characters"
          spellCheck={false}
          enterKeyHint="enter"
          aria-describedby="scan-help"
          className="h-12 pl-10 font-mono text-lg"
        />
      </div>
      <p id="scan-help" className="text-sm text-muted-foreground">
        Scan a barcode, or type an ISBN and press Enter.
      </p>
    </form>
  )
}
