// Puts the built editor where the .NET server serves it from.
import { cp, rm } from 'node:fs/promises'

const source = new URL('../.output/public/', import.meta.url)
const target = new URL('../../Bijou.Trades.Server/wwwroot/_cms/', import.meta.url)
await rm(target, { recursive: true, force: true })
await cp(source, target, { recursive: true })
console.log('Editor copied to Bijou.Trades.Server/wwwroot/_cms')
