/** A percentage for display. With nothing behind it (null) there is no score, so a dash and never a number. */
export const percentOrDash = (value: number | null | undefined): string => (value == null ? '–' : `${value}%`)
