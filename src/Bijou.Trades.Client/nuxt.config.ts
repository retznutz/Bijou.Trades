// https://nuxt.com/docs/api/configuration/nuxt-config
import tailwindcss from '@tailwindcss/vite'
import { defineEventHandler, getRequestHeader, proxyRequest } from 'h3'
import cmsPreset from './app/presets/cms'

const server = process.env.CMS_SERVER ?? 'http://localhost:5080'

export default defineNuxtConfig({
  modules: ['@nuxt/eslint', '@primevue/nuxt-module', '@pinia/nuxt'],

  // The editor is a plain static bundle that .NET serves. No Node runs in production.
  ssr: false,

  devtools: { enabled: false },

  app: {
    baseURL: '/_cms/',
    head: {
      htmlAttrs: { lang: 'en' },
      title: 'Editor',
      meta: [
        { name: 'viewport', content: 'width=device-width, initial-scale=1' },
        { name: 'robots', content: 'noindex' }
      ]
    }
  },

  css: ['~/assets/css/main.css', 'primeicons/primeicons.css'],

  compatibilityDate: '2025-07-15',

  nitro: {
    devProxy: { '/_cms/api': { target: `${server}/_cms/api` } }
  },

  // The public site comes from the CMS server. Without this, Nuxt sends every other address back to /_cms/.
  devServerHandlers: [
    {
      handler: defineEventHandler((event) => {
        if (event.path.startsWith('/_')) return
        return proxyRequest(event, server + event.path, {
          headers: { accept: getRequestHeader(event, 'accept') ?? '*/*' },
          fetchOptions: { redirect: 'manual' }
        })
      })
    }
  ],

  vite: { plugins: [tailwindcss()] },

  telemetry: false,

  eslint: {
    config: { stylistic: { commaDangle: 'never', braceStyle: '1tbs' } }
  },

  primevue: {
    components: {
      include: [
        'AutoComplete',
        'Button',
        'Checkbox',
        'Column',
        'ConfirmDialog',
        'DataTable',
        'DatePicker',
        'Dialog',
        'InputNumber',
        'InputText',
        'Menu',
        'Message',
        'Password',
        'ProgressSpinner',
        'Select',
        'SelectButton',
        'Tag',
        'Textarea',
        'Toast',
        'ToggleSwitch'
      ]
    },
    directives: { include: ['Tooltip'] },
    options: {
      theme: { preset: cmsPreset, options: { darkModeSelector: 'system' } }
    }
  }
})
