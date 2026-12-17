The photo shows what came out of one wrapped gift at an office gift exchange in Taiwan. List every distinct product in it and estimate the usual retail price range of each one when new in Taiwan (PChome 24h, momo, Shopee TW, brand stores), in TWD. Rules:
- One entry per product that is sold on its own.
- A set or gift box sold as one product (a hand-cream trio in its box, a tea gift box, a LEGO set) is one entry priced as the set.
- A multipack of identical products is one entry with `quantity` and the price per unit.
- Accessories that come in the product's box (cable, case, manual, spare parts) are part of that product, not entries.
- Ignore wrapping paper, ribbons, gift bags, cards, receipts, boxes the gift was packed in, people, hands and the background.
- A gift card or voucher is priced at its face value if readable.
- Names: short zh-TW (Taiwan wording) and English, with the brand only if it is visible.
- If nothing is recognisable (still wrapped, blurry), return an empty `items` list.
- `lowTwd` and `highTwd` are whole NT$ per unit; `confidence` (0 to 1) is how sure you are of the product and its price.
Answer only with the JSON object. Do not run any commands or read any files; everything you need is in the photo.
