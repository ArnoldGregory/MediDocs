import React, { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { toast } from 'sonner'
import { Stethoscope, ShieldCheck } from 'lucide-react'
import { auth } from '../lib/api'
import { Button } from '../components/ui/button'
import { Input, Label } from '../components/ui/input'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '../components/ui/card'

export default function LoginPage() {
  const [step, setStep] = useState('credentials')
  const [username, setUsername] = useState('admin@medidocs.local')
  const [password, setPassword] = useState('MediDocs2026!')
  const [otp, setOtp] = useState('')
  const [verify, setVerify] = useState(null)
  const [loading, setLoading] = useState(false)
  const navigate = useNavigate()

  const submitCredentials = async (e) => {
    e.preventDefault()
    setLoading(true)
    try {
      const res = await auth.login(username, password)
      if (res.success) {
        // Step 1 done: password verified; now expect OTP (returned inline in demo).
        setVerify(res.data)
        setStep('otp')
        toast.success(res.message || 'Enter the OTP to continue')
      } else if (res.action === 'MFARequired') {
        setVerify(res.data)
        setStep('otp')
      } else {
        toast.error(res.message || 'Login failed')
      }
    } catch (err) {
      toast.error('Login failed — is the API running?')
    } finally {
      setLoading(false)
    }
  }

  const submitOtp = async (e) => {
    e.preventDefault()
    if (!otp.trim()) return
    setLoading(true)
    try {
      const res = await auth.verifyOtp(Number(verify.user_id), otp)
      if (res.success && res.data?.accessToken) {
        localStorage.setItem('medidocs_token', res.data.accessToken)
        localStorage.setItem('medidocs_refresh', res.data.refreshToken)
        localStorage.setItem('medidocs_user', res.data.name || res.data.email || '')
        toast.success('Logged in')
        navigate('/upload')
      } else {
        toast.error(res.message || 'Invalid OTP')
      }
    } catch (err) {
      toast.error('Invalid or expired OTP')
    } finally {
      setLoading(false)
    }
  }

  return (
    <div className="min-h-screen flex items-center justify-center bg-background">
      <Card className="w-full max-w-md">
        <CardHeader className="items-center text-center">
          <div className="h-12 w-12 rounded-2xl bg-primary flex items-center justify-center text-primary-foreground mb-2">
            {step === 'credentials' ? <Stethoscope className="h-6 w-6" /> : <ShieldCheck className="h-6 w-6" />}
          </div>
          <CardTitle>MediDocs</CardTitle>
          <CardDescription>
            {step === 'credentials'
              ? 'Sign in to the clinical document workstation'
              : `One-time code sent for ${verify?.username || ''}`}
          </CardDescription>
        </CardHeader>
        <CardContent>
          {step === 'credentials' ? (
            <form onSubmit={submitCredentials} className="space-y-4">
              <div className="space-y-2">
                <Label htmlFor="username">Username or email</Label>
                <Input id="username" value={username} onChange={(e) => setUsername(e.target.value)} />
              </div>
              <div className="space-y-2">
                <Label htmlFor="password">Password</Label>
                <Input id="password" type="password" value={password} onChange={(e) => setPassword(e.target.value)} />
              </div>
              <Button type="submit" className="w-full" disabled={loading}>
                {loading ? 'Checking...' : 'Continue'}
              </Button>
            </form>
          ) : (
            <form onSubmit={submitOtp} className="space-y-4">
              <div className="space-y-2">
                <Label htmlFor="otp">One-time code</Label>
                <Input
                  id="otp"
                  value={otp}
                  onChange={(e) => setOtp(e.target.value)}
                  placeholder="6-digit code"
                  inputMode="numeric"
                />
                <p className="text-xs text-muted-foreground">
                  {verify?.otp ? `Demo OTP: ${verify.otp}` : 'Enter the code from your authenticator.'}
                </p>
              </div>
              <Button type="submit" className="w-full" disabled={loading}>
                {loading ? 'Verifying...' : 'Verify'}
              </Button>
              <Button
                type="button"
                variant="ghost"
                className="w-full"
                onClick={() => { setStep('credentials'); setVerify(null); setOtp('') }}
              >
                Back
              </Button>
            </form>
          )}
        </CardContent>
      </Card>
    </div>
  )
}
