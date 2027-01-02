import { financialYears } from './years'

type Props = {
  count?: number
  label?: (fy: string) => string
}

/** The options of a financial-year list: the current year first, then the years before it. */
export function FyOptions({ count, label = fy => `FY ${fy}` }: Props) {
  return <>{financialYears(count).map(fy => <option key={fy} value={fy}>{label(fy)}</option>)}</>
}
