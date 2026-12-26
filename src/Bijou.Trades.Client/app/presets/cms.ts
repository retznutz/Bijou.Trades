import { definePreset } from '@primeuix/themes'
import Aura from '@primeuix/themes/aura'

/** Quiet petrol tones, so the site being edited stays the most colourful thing on screen. */
const slate = {
  0: '#ffffff',
  50: '#f4f7f7',
  100: '#e7eded',
  200: '#d2dcdc',
  300: '#b0bfc0',
  400: '#839799',
  500: '#637779',
  600: '#4c5f61',
  700: '#384a4c',
  800: '#233335',
  900: '#162426',
  950: '#0d1718'
}

export default definePreset(Aura, {
  primitive: {
    borderRadius: { none: '0', xs: '2px', sm: '3px', md: '4px', lg: '6px', xl: '8px' }
  },
  semantic: {
    primary: {
      50: '#eaf6f6',
      100: '#cdeaeb',
      200: '#9dd5d8',
      300: '#64b9be',
      400: '#2f979e',
      500: '#127a82',
      600: '#0a5c66',
      700: '#094b54',
      800: '#0a3d44',
      900: '#0b3339',
      950: '#052024'
    },
    colorScheme: {
      light: {
        surface: slate,
        primary: {
          color: '{primary.600}',
          contrastColor: '#ffffff',
          hoverColor: '{primary.700}',
          activeColor: '{primary.800}'
        }
      },
      dark: { surface: slate }
    }
  }
})
