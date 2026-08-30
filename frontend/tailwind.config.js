/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{js,jsx}'],
  theme: {
    extend: {
      colors: {
        border: 'hsl(214 32% 91%)',
        input: 'hsl(214 32% 91%)',
        ring: 'hsl(199 89% 48%)',
        background: 'hsl(210 40% 98%)',
        foreground: 'hsl(222 47% 11%)',
        primary: { DEFAULT: 'hsl(199 89% 40%)', foreground: 'hsl(0 0% 100%)' },
        secondary: { DEFAULT: 'hsl(214 32% 95%)', foreground: 'hsl(222 47% 20%)' },
        destructive: { DEFAULT: 'hsl(0 72% 51%)', foreground: 'hsl(0 0% 100%)' },
        muted: { DEFAULT: 'hsl(214 32% 94%)', foreground: 'hsl(215 16% 47%)' },
        accent: { DEFAULT: 'hsl(199 89% 94%)', foreground: 'hsl(199 89% 30%)' },
        card: { DEFAULT: 'hsl(0 0% 100%)', foreground: 'hsl(222 47% 11%)' }
      },
      borderRadius: {
        xl: '0.75rem',
        '2xl': '1rem'
      }
    }
  },
  plugins: []
}
