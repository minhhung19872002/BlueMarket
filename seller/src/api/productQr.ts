// UC09: product QR codes — PNG for one product, a printable A4 sheet for several.
import { download } from './orders'

export const productQrApi = {
  png: (shopId: string, productId: string) => download(`/seller/shops/${shopId}/products/${productId}/qr`),
  sheet: (shopId: string, productIds: string[]) => download(`/seller/shops/${shopId}/products/qr-sheet`, false, { productIds }),
}

/** Saves (PNG) or opens (PDF) a downloaded file. */
export const saveBlob = (blob: Blob, name: string, open = false) => {
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  if (open) a.target = '_blank'
  a.download = name
  a.click()
  setTimeout(() => URL.revokeObjectURL(url), 60_000)
}
