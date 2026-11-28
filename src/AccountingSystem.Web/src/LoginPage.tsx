import { useState } from 'react'
import {
  ArrowRight,
  BookOpen,
  Eye,
  EyeOff,
  KeyRound,
  Lock,
  ShieldCheck,
  Sparkles,
  User
} from 'lucide-react'
import {
  loadUserProfile,
  setAuthenticated,
  type UserProfileData
} from './UserProfile'

export function LoginPage({
  onLoginSuccess
}: {
  onLoginSuccess: () => void
}) {
  const [profile, setProfile] = useState<UserProfileData>(loadUserProfile())
  const [passkey, setPasskey] = useState('')
  const [showPass, setShowPass] = useState(false)
  const [error, setError] = useState('')
  const [submitting, setSubmitting] = useState(false)

  const handleLogin = (e: React.FormEvent) => {
    e.preventDefault()
    setError('')
    setSubmitting(true)

    setTimeout(() => {
      if (passkey === profile.passkey) {
        setAuthenticated(true)
        onLoginSuccess()
      } else {
        setError('Invalid passkey. Please check and try again.')
        setSubmitting(false)
      }
    }, 200)
  }

  const bgStyle = profile.bgImage
    ? {
        backgroundImage: `linear-gradient(rgba(15, 23, 42, ${profile.bgOverlay / 100}), rgba(15, 23, 42, ${profile.bgOverlay / 100})), url('${profile.bgImage}')`,
        filter: profile.bgBlur > 0 ? `blur(0px)` : undefined
      }
    : {}

  return (
    <div className="login-portal" style={bgStyle}>
      <div className="login-backdrop-blur" style={{ backdropFilter: `blur(${profile.bgBlur}px)` }} />
      <div className="login-card-container">
        <div className="login-card">
          <div className="login-brand">
            <div className="login-logo-mark">
              <BookOpen size={28} strokeWidth={2.4} />
            </div>
            <h1>Ledgerdesk</h1>
            <p className="login-subtitle">Accounting & Financial Management System</p>
          </div>

          <div className="login-avatar-block">
            {profile.avatar ? (
              <img src={profile.avatar} alt={profile.name} className="login-user-avatar" />
            ) : (
              <div className="login-user-avatar placeholder">
                <User size={34} />
              </div>
            )}
            <div className="login-user-meta">
              <h2 className="login-user-name">{profile.name}</h2>
              <span className="login-user-role">{profile.title}</span>
            </div>
          </div>

          <form onSubmit={handleLogin} className="login-form">
            {error && (
              <div className="login-error-alert" role="alert">
                <Lock size={15} />
                <span>{error}</span>
              </div>
            )}

            <div className="login-field-group">
              <label htmlFor="passkey-input">Security Passkey</label>
              <div className="passkey-input-wrapper">
                <KeyRound size={18} className="input-prefix-icon" />
                <input
                  id="passkey-input"
                  type={showPass ? 'text' : 'password'}
                  placeholder="Enter your passkey"
                  value={passkey}
                  onChange={e => {
                    setPasskey(e.target.value)
                    if (error) setError('')
                  }}
                  autoFocus
                  required
                />
                <button
                  type="button"
                  className="show-pass-toggle"
                  onClick={() => setShowPass(!showPass)}
                  aria-label={showPass ? 'Hide passkey' : 'Show passkey'}
                >
                  {showPass ? <EyeOff size={17} /> : <Eye size={17} />}
                </button>
              </div>
              <span className="field-hint">Default passkey is <strong>1234</strong> (can be changed in settings)</span>
            </div>

            <button type="submit" className="login-submit-btn" disabled={submitting}>
              <span>{submitting ? 'Authenticating…' : 'Unlock Workspace'}</span>
              <ArrowRight size={18} />
            </button>
          </form>

          <div className="login-footer">
            <div className="security-tag">
              <ShieldCheck size={14} />
              <span>Offline-first Private SQLite Ledger</span>
            </div>
          </div>
        </div>
      </div>
    </div>
  )
}
