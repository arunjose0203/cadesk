import type { ReactNode } from 'react'
import { evaluateSchemaCurrency, type BuiltInSchemaKey } from './schemaCurrency.ts'

export function SchemaNotice({
  schemaKey,
  targetPeriod,
  children,
}: {
  schemaKey: BuiltInSchemaKey
  targetPeriod?: string | null
  children?: ReactNode
}) {
  const { meta, isStale, warning } = evaluateSchemaCurrency(schemaKey, targetPeriod)

  return (
    <div
      role={isStale ? 'alert' : 'note'}
      style={{
        padding: '10px 12px',
        borderRadius: '6px',
        fontSize: '12px',
        lineHeight: 1.45,
        backgroundColor: isStale ? '#fffbeb' : 'var(--card-subtle)',
        border: `1px solid ${isStale ? '#f59e0b' : 'var(--border)'}`,
        color: isStale ? '#92400e' : 'var(--text-secondary)',
      }}
    >
      <div>
        <strong>{isStale ? 'Schema refresh notice:' : 'Built-in schema:'}</strong>{' '}
        {isStale
          ? warning
          : `${meta.formName} (${meta.builtInVersion}, verified through ${meta.verifiedThroughLabel}). Always import the downloaded file into the official ${meta.authority} tool before filing.`}
      </div>
      {children}
    </div>
  )
}
