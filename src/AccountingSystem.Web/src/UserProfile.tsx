import { useState, useEffect, useRef } from 'react'
import {
  Camera,
  Check,
  Eye,
  EyeOff,
  Image as ImageIcon,
  KeyRound,
  Lock,
  LogOut,
  RefreshCw,
  Shield,
  Trash2,
  Upload,
  User
} from 'lucide-react'
import { Heading, type OpenModal } from './ui'

export type UserProfileData = {
  name: string
  title: string
  avatar: string | null
  passkey: string
  bgImage: string | null
  bgOverlay: number
  bgBlur: number
}

const DEFAULT_PROFILE: UserProfileData = {
  name: 'Ledger Administrator',
  title: 'Financial Controller',
  avatar: null,
  passkey: '1234', // Default single-user passkey
  bgImage: 'https://images.unsplash.com/photo-1554224155-6726b3ff858f?auto=format&fit=crop&w=1920&q=80',
  bgOverlay: 60,
  bgBlur: 2
}

const STORAGE_KEY = 'ledgerdesk_user_profile'
const SESSION_AUTH_KEY = 'ledgerdesk_auth_session'

export function loadUserProfile(): UserProfileData {
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    if (raw) return { ...DEFAULT_PROFILE, ...JSON.parse(raw) }
  } catch {}
  return DEFAULT_PROFILE
}

export function saveUserProfile(profile: UserProfileData) {
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(profile))
  } catch {}
}

export function isUserAuthenticated(): boolean {
  return sessionStorage.getItem(SESSION_AUTH_KEY) === 'authenticated'
}

export function setAuthenticated(val: boolean) {
  if (val) {
    sessionStorage.setItem(SESSION_AUTH_KEY, 'authenticated')
  } else {
    sessionStorage.removeItem(SESSION_AUTH_KEY)
  }
}

// Preset modern architectural & finance wallpapers
export const BACKGROUND_PRESETS = [
  {
    name: 'Modern Financial Tower',
    url: 'https://images.unsplash.com/photo-1486406146926-c627a92ad1ab?auto=format&fit=crop&w=1920&q=80'
  },
  {
    name: 'Executive Minimalist Desk',
    url: 'https://images.unsplash.com/photo-1497366216548-37526070297c?auto=format&fit=crop&w=1920&q=80'
  },
  {
    name: 'Finance & Ledger Concept',
    url: 'https://images.unsplash.com/photo-1554224155-6726b3ff858f?auto=format&fit=crop&w=1920&q=80'
  },
  {
    name: 'Blue Hour Skyline',
    url: 'https://images.unsplash.com/photo-1519501025264-65ba15a82390?auto=format&fit=crop&w=1920&q=80'
  },
  {
    name: 'Nordic Dark Architecture',
    url: 'https://images.unsplash.com/photo-1507679799987-c73779587ccf?auto=format&fit=crop&w=1920&q=80'
  }
]

export function UserSettingsView({
  notify,
  onProfileUpdated
}: {
  notify: (msg: string) => void
  onProfileUpdated: (p: UserProfileData) => void
}) {
  const [profile, setProfile] = useState<UserProfileData>(loadUserProfile())
  const [currentPass, setCurrentPass] = useState('')
  const [newPass, setNewPass] = useState('')
  const [confirmPass, setConfirmPass] = useState('')
  const [showCurrent, setShowCurrent] = useState(false)
  const [showNew, setShowNew] = useState(false)
  const [passError, setPassError] = useState('')
  const [passSuccess, setPassSuccess] = useState('')

  const fileInputRef = useRef<HTMLInputElement>(null)
  const bgInputRef = useRef<HTMLInputElement>(null)

  const handleAvatarUpload = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    if (!file) return
    if (!file.type.startsWith('image/')) {
      notify('Please select an image file.')
      return
    }
    const reader = new FileReader()
    reader.onload = () => {
      const updated = { ...profile, avatar: reader.result as string }
      setProfile(updated)
      saveUserProfile(updated)
      onProfileUpdated(updated)
      notify('Profile photo updated.')
    }
    reader.readAsDataURL(file)
  }

  const handleCustomBgUpload = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    if (!file) return
    const reader = new FileReader()
    reader.onload = () => {
      const updated = { ...profile, bgImage: reader.result as string }
      setProfile(updated)
      saveUserProfile(updated)
      onProfileUpdated(updated)
      notify('Custom background wallpaper updated.')
    }
    reader.readAsDataURL(file)
  }

  const handleSaveInfo = () => {
    saveUserProfile(profile)
    onProfileUpdated(profile)
    notify('Profile details saved.')
  }

  const handleChangePasskey = (e: React.FormEvent) => {
    e.preventDefault()
    setPassError('')
    setPassSuccess('')

    if (currentPass !== profile.passkey) {
      setPassError('The current passkey is incorrect.')
      return
    }
    if (!newPass || newPass.length < 4) {
      setPassError('New passkey must be at least 4 characters.')
      return
    }
    if (newPass !== confirmPass) {
      setPassError('Confirmation passkey does not match.')
      return
    }

    const updated = { ...profile, passkey: newPass }
    setProfile(updated)
    saveUserProfile(updated)
    onProfileUpdated(updated)
    setCurrentPass('')
    setNewPass('')
    setConfirmPass('')
    setPassSuccess('Passkey changed successfully!')
    notify('Security passkey updated successfully.')
  }

  return (
    <div className="user-settings-page">
      <Heading
        title="User Profile & Security"
        description="Personalize your identity, workspace theme, login wallpaper, and access security passkey."
      />

      <div className="settings-cards-grid">
        {/* Profile Card */}
        <div className="panel profile-panel">
          <div className="panel-head">
            <h2>Identity & Avatar</h2>
            <p>Your local operator persona shown across Ledgerdesk</p>
          </div>
          <div className="avatar-section">
            <div className="avatar-preview-wrap">
              {profile.avatar ? (
                <img src={profile.avatar} alt="Avatar" className="avatar-preview-img" />
              ) : (
                <div className="avatar-placeholder">
                  <User size={38} />
                </div>
              )}
              <button
                type="button"
                className="avatar-change-btn"
                title="Upload photo"
                onClick={() => fileInputRef.current?.click()}
              >
                <Camera size={16} />
              </button>
              <input
                ref={fileInputRef}
                type="file"
                accept="image/*"
                style={{ display: 'none' }}
                onChange={handleAvatarUpload}
              />
            </div>
            {profile.avatar && (
              <button
                type="button"
                className="button secondary small remove-avatar-btn"
                onClick={() => {
                  const updated = { ...profile, avatar: null }
                  setProfile(updated)
                  saveUserProfile(updated)
                  onProfileUpdated(updated)
                  notify('Profile photo removed.')
                }}
              >
                <Trash2 size={14} /> Remove photo
              </button>
            )}
          </div>

          <div className="form-grid mt-4">
            <label className="field wide">
              <span>Full Name</span>
              <input
                type="text"
                value={profile.name}
                onChange={e => setProfile({ ...profile, name: e.target.value })}
              />
            </label>
            <label className="field wide">
              <span>Role / Title</span>
              <input
                type="text"
                value={profile.title}
                onChange={e => setProfile({ ...profile, title: e.target.value })}
              />
            </label>
          </div>
          <div className="panel-footer mt-4">
            <button className="button primary" onClick={handleSaveInfo}>
              Save Profile
            </button>
          </div>
        </div>

        {/* Security / Passkey Card */}
        <div className="panel security-panel">
          <div className="panel-head">
            <div>
              <h2>Change Passkey</h2>
              <p>Protect your ledger with a secret master passkey</p>
            </div>
            <Shield size={20} className="text-muted" />
          </div>

          <form onSubmit={handleChangePasskey} className="passkey-form">
            {passError && <div className="pass-msg error">{passError}</div>}
            {passSuccess && <div className="pass-msg success">{passSuccess}</div>}

            <label className="field wide">
              <span>Current Passkey</span>
              <div className="input-with-icon">
                <input
                  type={showCurrent ? 'text' : 'password'}
                  value={currentPass}
                  onChange={e => setCurrentPass(e.target.value)}
                  placeholder="Enter current passkey"
                  required
                />
                <button
                  type="button"
                  className="icon-action-btn"
                  onClick={() => setShowCurrent(!showCurrent)}
                >
                  {showCurrent ? <EyeOff size={16} /> : <Eye size={16} />}
                </button>
              </div>
            </label>

            <label className="field wide">
              <span>New Passkey</span>
              <div className="input-with-icon">
                <input
                  type={showNew ? 'text' : 'password'}
                  value={newPass}
                  onChange={e => setNewPass(e.target.value)}
                  placeholder="Min 4 characters"
                  required
                />
                <button
                  type="button"
                  className="icon-action-btn"
                  onClick={() => setShowNew(!showNew)}
                >
                  {showNew ? <EyeOff size={16} /> : <Eye size={16} />}
                </button>
              </div>
            </label>

            <label className="field wide">
              <span>Confirm New Passkey</span>
              <input
                type="password"
                value={confirmPass}
                onChange={e => setConfirmPass(e.target.value)}
                placeholder="Re-enter new passkey"
                required
              />
            </label>

            <div className="panel-footer mt-4">
              <button type="submit" className="button primary">
                <KeyRound size={16} /> Update Passkey
              </button>
            </div>
          </form>
        </div>

        {/* Wallpaper & Theme Customization Card */}
        <div className="panel wallpaper-panel full-span">
          <div className="panel-head">
            <div>
              <h2>Login Screen Wallpaper & Aesthetics</h2>
              <p>Customize the visual backdrop and theme styling of your sign-in portal</p>
            </div>
            <ImageIcon size={20} className="text-muted" />
          </div>

          <div className="wallpaper-presets-grid">
            {BACKGROUND_PRESETS.map((preset, idx) => (
              <div
                key={preset.url}
                className={`preset-thumb-card ${profile.bgImage === preset.url ? 'selected' : ''}`}
                onClick={() => {
                  const updated = { ...profile, bgImage: preset.url }
                  setProfile(updated)
                  saveUserProfile(updated)
                  onProfileUpdated(updated)
                }}
              >
                <img src={preset.url} alt={preset.name} />
                <div className="preset-name">{preset.name}</div>
                {profile.bgImage === preset.url && (
                  <span className="selected-badge">
                    <Check size={14} />
                  </span>
                )}
              </div>
            ))}
          </div>

          <div className="custom-bg-bar">
            <div className="custom-url-input">
              <label>Custom Image URL</label>
              <input
                type="url"
                placeholder="https://..."
                value={profile.bgImage || ''}
                onChange={e => {
                  const updated = { ...profile, bgImage: e.target.value }
                  setProfile(updated)
                  saveUserProfile(updated)
                  onProfileUpdated(updated)
                }}
              />
            </div>
            <button
              type="button"
              className="button secondary"
              onClick={() => bgInputRef.current?.click()}
            >
              <Upload size={16} /> Upload Device File
            </button>
            <input
              ref={bgInputRef}
              type="file"
              accept="image/*"
              style={{ display: 'none' }}
              onChange={handleCustomBgUpload}
            />
          </div>

          <div className="sliders-row">
            <label className="slider-label">
              <span>Dark Overlay Tint: {profile.bgOverlay}%</span>
              <input
                type="range"
                min="20"
                max="90"
                value={profile.bgOverlay}
                onChange={e => {
                  const updated = { ...profile, bgOverlay: Number(e.target.value) }
                  setProfile(updated)
                  saveUserProfile(updated)
                  onProfileUpdated(updated)
                }}
              />
            </label>

            <label className="slider-label">
              <span>Background Blur: {profile.bgBlur}px</span>
              <input
                type="range"
                min="0"
                max="15"
                value={profile.bgBlur}
                onChange={e => {
                  const updated = { ...profile, bgBlur: Number(e.target.value) }
                  setProfile(updated)
                  saveUserProfile(updated)
                  onProfileUpdated(updated)
                }}
              />
            </label>
          </div>
        </div>
      </div>
    </div>
  )
}
