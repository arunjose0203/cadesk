import { useCallback, useEffect, useState } from 'react'
import { api, ApiError, type InvitationItem, type InviteCreated, type RoleItem, type UserListItem, type UserProfile } from './api'
import RoleEditor from './RoleEditor'

type Props = { can: (p: string) => boolean; me: UserProfile }

export default function UsersPage({ can, me }: Props) {
  const [users, setUsers] = useState<UserListItem[]>([])
  const [roles, setRoles] = useState<RoleItem[]>([])
  const [invites, setInvites] = useState<InvitationItem[]>([])
  const [invite, setInvite] = useState({ email: '', name: '', roleId: '' })
  const [link, setLink] = useState<string | null>(null)
  const [statusMsg, setStatusMsg] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const manage = can('users.manage')

  const load = useCallback(async () => {
    setUsers(await api<UserListItem[]>('/api/users'))
    const r = await api<RoleItem[]>('/api/roles')
    setRoles(r)
    setInvite(i => i.roleId ? i : { ...i, roleId: r.find(x => x.name === 'Staff')?.id ?? r[0]?.id ?? '' })
    if (manage) setInvites(await api<InvitationItem[]>('/api/invitations'))
  }, [manage])

  useEffect(() => { load().catch(() => {}) }, [load])

  const act = async (fn: () => Promise<unknown>) => {
    setBusy(true); setError(null); setStatusMsg(null)
    try { await fn(); await load() } catch (e) {
      setError(e instanceof ApiError ? (e.errors ? Object.values(e.errors).flat().join(' ') : e.message) : 'Failed')
    } finally { setBusy(false) }
  }

  const sendInvite = () => act(async () => {
    const r = await api<InviteCreated>('/api/invitations', { method: 'POST', body: JSON.stringify(invite) })
    setLink(`${location.origin}/?invite=${r.inviteToken}`)
    setInvite(i => ({ ...i, email: '', name: '' }))
  })

  const setActive = (u: UserListItem, isActive: boolean) =>
    act(() => api(`/api/users/${u.id}`, { method: 'PUT', body: JSON.stringify({ isActive }) }))

  const setRole = (u: UserListItem, roleId: string) =>
    act(() => api(`/api/users/${u.id}`, { method: 'PUT', body: JSON.stringify({ roleIds: [roleId] }) }))

  const resetMfa = (u: UserListItem) => act(async () => {
    await api(`/api/users/${u.id}/mfa/reset`, { method: 'POST' })
    setStatusMsg(`Two-step sign-in cleared for ${u.name}. Email notification sent to ${u.email}.`)
  })

  return (
    <>
      <section className="card">
        <h2>Users</h2>
        {error && <p className="error">{error}</p>}
        {statusMsg && <p className="ok">{statusMsg}</p>}
        <table>
          <thead><tr><th>Name</th><th>Email</th><th>Role</th><th>2-step</th><th>Status</th></tr></thead>
          <tbody>
            {users.map(u => (
              <tr key={u.id}>
                <td>{u.name}{u.id === me.id && <span className="muted"> (you)</span>}</td>
                <td>{u.email}</td>
                <td>
                  {manage ? (
                    <select value={u.roles[0]?.id ?? ''} onChange={e => setRole(u, e.target.value)}>
                      {roles.map(r => <option key={r.id} value={r.id}>{r.name}</option>)}
                    </select>
                  ) : u.roles.map(r => r.name).join(', ')}
                </td>
                <td>
                  {u.mfaEnabled ? 'On' : 'Off'}
                  {manage && u.id !== me.id && u.mfaEnabled && (
                    <button className="ghost" disabled={busy} onClick={() => resetMfa(u)} style={{ marginLeft: 8 }}>
                      Reset 2-step
                    </button>
                  )}
                </td>
                <td>
                  {u.isActive ? 'Active' : 'Inactive'}
                  {manage && u.id !== me.id && (
                    <button className="ghost" onClick={() => setActive(u, !u.isActive)}>
                      {u.isActive ? 'Deactivate' : 'Activate'}
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>

      {manage && (
        <section className="card">
          <h2>Invite a team member</h2>
          {me.emailVerified === false && (
            <p className="notice small">Verify your email address first to unlock team invitations.</p>
          )}
          <div className="grid">
            <input type="email" placeholder="Email" disabled={busy} value={invite.email} onChange={e => { const v = e.target.value; setInvite(i => ({ ...i, email: v })) }} />
            <input placeholder="Name (optional)" disabled={busy} value={invite.name} onChange={e => { const v = e.target.value; setInvite(i => ({ ...i, name: v })) }} />
            <select disabled={busy} value={invite.roleId} onChange={e => { const v = e.target.value; setInvite(i => ({ ...i, roleId: v })) }}>
              {roles.map(r => <option key={r.id} value={r.id}>{r.name}</option>)}
            </select>
            <button disabled={busy || !invite.roleId} onClick={sendInvite}>{busy ? 'Creating…' : 'Create invite'}</button>
          </div>
          {link && (
            <p className="small">
              Send this link to them (valid 7 days; email sending comes later):<br />
              <code className="break">{link}</code>
            </p>
          )}
          {invites.length > 0 && (
            <table>
              <thead><tr><th>Pending</th><th>Role</th><th>Expires</th><th /></tr></thead>
              <tbody>
                {invites.map(i => (
                  <tr key={i.id}>
                    <td>{i.email}</td><td>{i.roleName}</td><td>{new Date(i.expiresAt).toLocaleDateString()}</td>
                    <td><button className="ghost" onClick={() => act(() => api(`/api/invitations/${i.id}`, { method: 'DELETE' }))}>Revoke</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </section>
      )}

      <section className="card">
        <h2>Roles</h2>
        <table>
          <thead><tr><th>Role</th><th>Users</th><th>Permissions</th></tr></thead>
          <tbody>
            {roles.map(r => (
              <tr key={r.id}>
                <td>{r.name}{r.isSystem && <span className="muted"> (built-in)</span>}</td>
                <td>{r.userCount}</td>
                <td className="small">{r.permissions.join(', ')}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>

      {can('roles.manage') && <RoleEditor roles={roles} myPermissions={me.permissions} onChanged={() => load()} />}
    </>
  )
}
