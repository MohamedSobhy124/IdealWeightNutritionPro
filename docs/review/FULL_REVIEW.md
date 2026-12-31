# Full review: Ideal Weight Nutrition

Date: 23 December 2026. Branch `feature/ui-modernization-home-redesign`, commit `48e6887`. The findings below describe that commit. Batches 1 to 16 were approved from 24 December 2026 on; section 9 records what has been fixed since. That was the whole plan. What is still open is listed under the plan in section 7.

## 1. Summary

The storefront and admin are well structured, and the basics are sound: prices are calculated on the server, one customer cannot open another customer's order, payment callbacks are checked with the gateway, and every screen opens in both languages. The existing tests pass (97 backend, 23 frontend) and the production build succeeds.

It is not ready for heavy traffic or a big campaign. The serious problems are in five areas:

- **Privacy.** Anyone can open any guest order by changing a number in a link.
- **Payment return.** Customers coming back from Tabby or Tamara are left on an empty page.
- **Money and stock.** Refunds can exceed the order total, the last unit can be sold twice, and a cancelled order can return its stock several times.
- **Offers.** The shop shows flash and service offer prices, then charges the normal price.
- **Fulfilment.** The admin order page hides the flavour, size and combo contents, so staff can pack the wrong item.

### Top 10 priorities

| # | Finding | Why first | Effort |
|---|---|---|---|
| 1 | [SEC-01](#sec-01) Guest orders open to anyone | Names, phones, addresses and invoices exposed | M |
| 2 | [PAY-01](#pay-01) Tabby and Tamara return to an empty page | Customer pays and sees nothing | S |
| 3 | [ADM-01](#adm-01) Order page hides variant and combo contents | Wrong goods shipped | M |
| 4 | [PAY-02](#pay-02), [PAY-03](#pay-03) Refunds not capped; forced cancel keeps the money | Direct loss, customer disputes | M |
| 5 | [STK-01](#stk-01), [STK-02](#stk-02) Overselling and wrong stock counts | Orders you cannot fulfil | M |
| 6 | [CUS-01](#cus-01) Everyone is signed out after an hour | Affects customers and staff daily; small fix | S |
| 7 | [CUS-02](#cus-02), [CUS-03](#cus-03) Offer price shown, normal price charged | Trust and consumer-protection risk | M |
| 8 | [PRF-01](#prf-01) A live flash sale hangs server-rendered pages | Site down during a campaign, if Node hosting is used | S |
| 9 | [CUS-04](#cus-04), [CUS-05](#cus-05) Company checkout fails; Enter places the order | Lost and accidental orders | S |
| 10 | [ADM-02](#adm-02) Admin search always fails | Staff cannot find orders or products | S |

## 2. How this was tested

- **Isolation.** A copy of the app ran against its own local database (`IwnReview20261223`), with a stand-in payment gateway and mail catcher. The API's only database connection was to that copy. The hosted API, hosted database and real gateways were not used.
- **Screens.** 88 screens and screen states were opened in Chrome: customer screens in 9 combinations of width, language and theme, admin screens in 6.
- **Flows.** Checkout, payment, stock, refund, return, promo, session and role checks were run against the local API, including parallel requests.
- **Code.** All 251 API routes were checked for access rules.

Two notes on your brief:

- There is no "project-conventions" skill in the repo, so I followed the patterns in the code and docs.
- `appsettings.Development.local.json` no longer points at the hosted database; that entry is under a disabled key. It still holds payment, email and Google keys next to non-sandbox gateway addresses, so do not run the API with it. `environment.ts` does still point at the hosted API. (Since 28 December 2026 it uses the API on your own computer, see section 9.)

**Limits.** No real gateway, email or WhatsApp message was used. No real phone or Safari was used. Speed was measured on one computer without a slow network. The live database, live settings and package vulnerabilities were not checked.

**Added in batch 16.** Your export of the live database (28 December 2026) made it possible to compare its structure with the test copy. The columns were the same, but in the test copy the links between tables were switched off, a leftover of copying the data. They are on now and the checks were repeated. Section 9 says what that showed. From the data itself, only counts, amounts, statuses and dates were looked at, no customer details.

## 3. Coverage

**Tested** means the screen was opened and measured in that variant. It does not mean "no problems", and not every button was pressed; section 3.3 lists the flows that were run.

### 3.1 Customer, sign-in and account

Every screen below was opened at 320, 375, 430, 768 and 1920 px (Arabic, light), 375 px (English, dark), 1024 and 1366 px (English, light), and 1366 px (Arabic, dark).

| Screen | Mobile | Desktop | Arabic | English | Dark |
|---|---|---|---|---|---|
| Home | Tested | Tested | Tested | Tested | Tested |
| Shop | Tested | Tested | Tested | Tested | Tested |
| Search results, no results (375, 1366; 320 Arabic) | Tested | Tested | Tested | Tested | Tested |
| Product: simple, variable, out of stock, missing | Tested | Tested | Tested | Tested | Tested |
| Quick view | Not offered on phones | Tested | Code-only | Tested | Not checked |
| Cart page (empty, filled) and drawer | Tested | Tested | Tested | Tested | Tested |
| Checkout, first step and empty | Tested | Tested | Tested | Tested | Tested |
| Checkout, delivery to review steps | Tested | Tested | Code-only | Tested | Not checked |
| Order confirmation (allowed, denied) | Tested | Tested | Tested | Tested | Tested |
| Track order | Tested | Tested | Tested | Tested | Tested |
| Offers | Tested | Tested | Tested | Tested | Tested |
| Flash sales: list, detail | Tested | Tested | Tested | Tested | Tested |
| Combos: list, detail | Tested | Tested | Tested | Tested | Tested |
| Finder (first step; later steps code-only) | Tested | Tested | Tested | Tested | Tested |
| Wishlist | Tested | Tested | Tested | Tested | Tested |
| Services: list, detail, checkout, confirmation | Tested | Tested | Tested | Tested | Tested |
| Blog: list, detail | Tested | Tested | Tested | Tested | Tested |
| Content pages: about, privacy, terms, shipping, returns, help | Tested | Tested | Tested | Tested | Tested |
| Newsletter unsubscribe | Tested | Tested | Tested | Tested | Tested |
| 404 | Tested | Tested | Tested | Tested | Tested |
| Login, register, forgot password, reset password | Tested | Tested | Tested | Tested | Tested |
| Google callback (error state; real sign-in code-only) | Tested | Tested | Tested | Tested | Tested |
| Account, orders, subscriptions, returns | Tested | Tested | Tested | Tested | Tested |
| Return request (not-eligible state in all; form at 375 English) | Tested | Tested | Tested | Tested | Tested |
| Return detail | Tested | Tested | Tested | Tested | Tested |

### 3.2 Admin

Every screen below was opened at 375, 768, 1024, 1366 and 1920 px (Arabic, light) and 1366 px (English, dark). Dark mode in Arabic and dark mode on phones were **not checked**. English light was seen only on the order, flash sale and brand screens during flow tests.

| Screen | Mobile | Desktop | Arabic | English | Dark |
|---|---|---|---|---|---|
| Shell and dashboard | Tested | Tested | Tested | Tested | Tested |
| Orders: list, detail | Tested | Tested | Tested | Tested | Tested |
| Products: list, new, simple edit, variants edit | Tested | Tested | Tested | Tested | Tested |
| Categories, brands (lists) | Tested | Tested | Tested | Tested | Tested |
| Create/edit panels: brand | Code-only | Tested | Code-only | Tested | Not checked |
| Create/edit panels: categories, cities, areas, companies, users | Code-only | Code-only | Code-only | Code-only | Not checked |
| Stock notifications | Tested | Tested | Tested | Tested | Tested |
| Returns: list, detail | Tested | Tested | Tested | Tested | Tested |
| Reviews | Tested | Tested | Tested | Tested | Tested |
| Promo codes: list, new, edit | Tested | Tested | Tested | Tested | Tested |
| Flash sales: list, new, edit | Tested | Tested | Tested | Tested | Tested |
| Combos: list, new, edit | Tested | Tested | Tested | Tested | Tested |
| Newsletter | Tested | Tested | Tested | Tested | Tested |
| Blog: list, new, edit | Tested | Tested | Tested | Tested | Tested |
| Services: list, new, edit | Tested | Tested | Tested | Tested | Tested |
| Service offers: list, new, edit | Tested | Tested | Tested | Tested | Tested |
| Service purchases: list, detail | Tested | Tested | Tested | Tested | Tested |
| Cities, city areas (lists) | Tested | Tested | Tested | Tested | Tested |
| Companies, users (lists) | Tested | Tested | Tested | Tested | Tested |
| Video banner, storefront theme | Tested | Tested | Tested | Tested | Tested |

### 3.3 Flows run

- **Customer:** add to cart, guest checkout with email code up to payment, signed-in and company checkout, return from each gateway, failed payment, promo codes, flash and combo pricing, sign-up up to receiving the code, wrong password, expired session, logout, password change, return request by API, invoice access.
- **Admin:** all 47 list and detail reads as each role; process, ship, deliver, cancel, forced cancel, refund, return completion and rejection; search; moving between records; load failures.
- **Not run:** saving most admin forms, image and video upload, drag and drop, newsletter sending, real-time notifications, real Google sign-in. Saving the forms and uploading were tried in later batches. Not saving them here is how ADM-35 was missed.


## 4. Confirmed findings

**Proof:** *Ran* = reproduced on the local copy. *Code* = the full path was traced in code but not run.
**Changes:** what the fix would alter: API, DB (database) or Rule (business rule). These need your approval first.
**Effort:** S = under half a day, M = 1 to 2 days, L = more.

Path shorthand: `FE` = `frontend/src/app`, `ADM` = `frontend/src/app/features/admin`, `API` = `backend/src/IdealWeightNutrition.Api`, `SVC` = `backend/src/IdealWeightNutrition.Infrastructure/Services`.

### 4.1 Critical

<a id="sec-01"></a>
#### SEC-01. Anyone can open any guest order

**Fixed in batch 1.**
- **Where:** `GET /api/payments/tabby/return` and `/tamara/return`; order confirmation. **Proof:** Ran.
- **Evidence:** `API/Features/Payments/PaymentEndpoints.cs:155-181, 237-263`; `SVC/OrderAccessTokenService.cs`. Calling either address with only an order number returns a link with a valid access key. It works for guest orders with any payment method. Orders that belong to an account are not exposed.
- **Impact:** order numbers are sequential, so all guest names, emails, phones, addresses and invoices can be collected. The same key can open a return request.
- **Fix:** put an unguessable signed value in the return address when payment starts, and issue the key only when it matches. Then invalidate old keys.
- **Effort:** M. **Changes:** API.

<a id="pay-01"></a>
#### PAY-01. Customers returning from Tabby or Tamara see an empty page

**Fixed in batch 1.**
- **Where:** the same return addresses. **Proof:** Ran, including in a real browser with the stand-in gateway.
- **Evidence:** `API/Features/Payments/PaymentEndpoints.cs:177-181, 259-263`. The redirect is set but the reply goes out as `204 No Content`, so the browser ignores it. The Tabby service return also fails with 400 when `status` is missing.
- **Impact:** the customer pays and never reaches the confirmation. They may pay again or call support.
- **Fix:** send a real 302 redirect, with a test for each return address.
- **Effort:** S. **Changes:** none.

<a id="adm-01"></a>
#### ADM-01. Orders hide the variant and the combo contents

**Fixed in batch 8.**
- **Where:** admin order detail, return detail, invoice and order emails. **Proof:** Ran for the order page ([screenshot](evidence/admin-order-without-variant.jpg)); Code for the rest.
- **Evidence:** `SVC/AdminOrderService.cs:1069-1086`; `ADM/orders/admin-order-detail.component.html:124-131`; `SVC/OrderNotificationService.cs:248-259`; `SVC/CartService.cs:183-194`.
- **Impact:** a flavour or size order shows only the product name. A three-product combo shows as one unit of its first product. Staff can ship the wrong goods.
- **Fix:** return and show variant, combo name and combo contents everywhere. Ideally save the contents with the order, so later combo edits do not change old orders.
- **Effort:** M (L with the saved copy). **Changes:** API; DB for the saved copy.

<a id="prf-01"></a>
#### PRF-01. A live flash sale hangs every server-rendered page

**Fixed in batch 3.**

- **Where:** all storefront pages. **Proof:** Ran. With a sale on, the page had not answered after 12 seconds; with sales off it took about 0.5 seconds.
- **Evidence:** `FE/features/promotions/flash-sale-countdown.component.ts:89-94` starts a repeating timer on the server; the banner is on every page (`FE/app.component.html:4`). Active combos do the same on combo and offer pages.
- **Impact:** Critical if the live site uses Node (Render): the store stops answering during a campaign. With static publishing, the build is likely to fail during a campaign (suspected). See question 1.
- **Fix:** run the countdown only in the browser.
- **Effort:** S. **Changes:** none.

<a id="pay-27"></a>
#### PAY-27. A huge quantity makes an order almost free

**Found and fixed in batch 16.**
- **Where:** cart and checkout, also for guests. **Proof:** Ran on the test copy, with the API from before that batch. Goods for AED 141 were ordered for AED 25, the delivery charge alone.
- **Evidence:** `SVC/CartService.cs` added a new quantity to the one in the cart without a limit. A number that gets too large turns negative, and a negative line lowers the total.
- **Impact:** goods for nothing, for anyone who finds it. The code of the old shop adds up in the same way, so the live shop is probably open to it until the new one is published. The live data of 28 December 2026 shows no sign of it: no quantity is below 1 and no order total is 0 or less.
- **Fix:** quantities cannot turn negative, and checkout refuses a line below 1.
- **Effort:** S. **Changes:** none.

### 4.2 High: money, orders and stock

<a id="pay-02"></a>
#### PAY-02. Refunds are not added up or protected from double submit

**Fixed in batch 4.**

- **Where:** `POST /api/admin/orders/{id}/refund`. **Proof:** Ran. Three refunds of AED 300 were accepted on an AED 383 order. Four parallel full refunds produced two gateway refunds.
- **Evidence:** `SVC/AdminOrderService.cs:712-722, 749-800`; the form suggests the full total again (`ADM/orders/admin-order-detail.component.ts:452`).
- **Impact:** customers can be refunded more than they paid. The real gateway may refuse, but nothing on our side stops it.
- **Fix:** store each refund, cap at the remaining amount, allow one at a time, show the history.
- **Effort:** M. **Changes:** API, DB.

<a id="pay-03"></a>
#### PAY-03. Forced cancel of a paid order keeps the money and blocks the refund

**Fixed in batch 4.**

- **Where:** order detail, danger zone. **Proof:** Ran. Nothing was sent to the gateway and the refund was then refused.
- **Evidence:** `SVC/AdminOrderService.cs:555-596, 716-717`.
- **Impact:** the customer has paid, the order is cancelled, and staff cannot refund from the admin.
- **Fix:** refuse forced cancel on paid orders, or refund first. Require a reason.
- **Effort:** S. **Changes:** API, Rule.

#### PAY-04. "Complete & refund" on a return sends no money

**Fixed in batch 4.**

- **Where:** admin return detail. **Proof:** Code.
- **Evidence:** `SVC/ReturnService.cs:285-295`; `ADM/returns/admin-return-detail.component.html:112-122`.
- **Impact:** staff believe the customer was refunded. The whole order is marked refunded even for one item, and the real refund is then blocked.
- **Fix:** send the refund for the return amount, or rename it "Record refund" and require a transaction number.
- **Effort:** M. **Changes:** API, Rule.

#### PAY-05. Paid orders are cancelled when the gateway is down

**Fixed in batch 6.**
- **Where:** background payment check. **Proof:** Ran. A paid order was cancelled during a simulated outage.
- **Evidence:** `SVC/PaymentService.cs:1780-1850`. A failed check is treated like "not paid" once the 20-minute limit passes.
- **Impact:** the customer has paid but the order is cancelled.
- **Fix:** cancel only on a clear "not paid" answer; otherwise keep trying and alert staff.
- **Effort:** S. **Changes:** Rule.

#### PAY-06. A product order and a service purchase can share one card payment reference

**Fixed in batch 6.**
- **Where:** Geidea payments. **Proof:** Ran with the stand-in gateway. A service purchase was marked paid because an order had the same number and amount.
- **Evidence:** `SVC/PaymentService.cs:571-587, 654, 1262, 1335`.
- **Impact:** a service can be given away, or a genuine payment refused.
- **Fix:** use prefixes such as `ORD-` and `SVC-`, save Geidea's own number, and reject a missing amount.
- **Effort:** M. **Changes:** DB.

#### PAY-07. A promo discount still counts a combo that has ended

**Fixed in batch 7.**
- **Where:** cart and checkout. **Proof:** Ran. AED 179 of goods with a 30% code came to AED 0; the customer paid only AED 25 delivery.
- **Evidence:** `SVC/CartService.cs:648, 818-833`; `SVC/CheckoutService.cs:272-275`.
- **Impact:** products can be bought for almost nothing.
- **Fix:** calculate the discount from the same items that are priced, and cap it.
- **Effort:** S. **Changes:** none.

#### PAY-08. Promo limits do not apply to guests

**Fixed in batch 7.**
- **Where:** cart and checkout. **Proof:** Ran. This is already open question Q5 in the payments plan.
- **Evidence:** `SVC/PromoCodeService.cs:50`; `SVC/CheckoutService.cs:397`; `SVC/PaymentService.cs:1144`.
- **Impact:** a one-use code works without limit for guests, and those uses are not counted.
- **Fix:** count every order, by email for guests.
- **Effort:** M. **Changes:** DB, Rule.

#### PAY-09. Product promo codes also work on services, without limits

**Fixed in batch 7.**
- **Where:** service checkout. **Proof:** Ran. A used-up code set to exclude services took AED 30 off.
- **Evidence:** `SVC/ServiceCheckoutService.cs:405-447`. "Exclude all services" is saved but never read.
- **Impact:** unlimited discounts on services; a 100% code makes them free.
- **Fix:** use one promo check for products and services, and record the use.
- **Effort:** M. **Changes:** DB, Rule.

#### PAY-10. Refunded and unpaid orders can be moved to processing

**Fixed in batch 4.**

- **Where:** order detail. **Proof:** Ran for a refunded order.
- **Evidence:** `SVC/AdminOrderService.cs:352-359, 378-400, 449-485, 528-554`.
- **Impact:** goods can be shipped for refunded or unpaid orders. Forced completion marks an order paid without taking stock.
- **Fix:** one table of allowed status changes, used by the server and the screen.
- **Effort:** M. **Changes:** API, Rule.

<a id="stk-01"></a>
#### STK-01. The last unit can be sold more than once

**Fixed in batch 5.**

- **Where:** checkout and payment confirmation. **Proof:** Ran. Two orders for one remaining unit were both paid. This is open question Q2 in the payments plan.
- **Evidence:** `SVC/InventoryService.cs:158-162, 242-276`; stock is reduced after payment and stops at 0.
- **Impact:** you take money for goods you do not have, with no warning.
- **Fix:** reserve stock when the order is placed and release it on cancel or expiry. At minimum, flag the shortage to staff.
- **Effort:** M. **Changes:** DB, Rule.

<a id="stk-02"></a>
#### STK-02. Stock goes wrong when actions happen together

**Fixed in batch 5.**

- **Where:** payment confirmation and cancel. **Proof:** Ran. Eight parallel paid orders reduced stock by 4 instead of 8. Four parallel cancels of a 5-unit order left 60 in stock instead of 50.
- **Evidence:** `SVC/InventoryService.cs:242-276, 406-440`; `SVC/AdminOrderService.cs:447-485`.
- **Impact:** stock counts drift, which leads to overselling.
- **Fix:** change stock with a single database update, and let only one cancel succeed.
- **Effort:** M. **Changes:** none.

#### STK-03. Products with variants cannot be bought when the parent count is 0

**Fixed in batch 5.**

- **Where:** checkout. **Proof:** Ran. A variant with 20 in stock was refused: "Only 0 item(s) available".
- **Evidence:** `SVC/InventoryService.cs:158-162, 276`; `SVC/AdminProductService.cs:229-252`. The parent count goes down with sales and staff cannot edit it.
- **Impact:** in-stock products stop selling, and staff cannot see why.
- **Fix:** ignore the parent count for variant products and correct existing rows once.
- **Effort:** S. **Changes:** DB (data correction).

#### STK-04. Saving a product puts sold units back in stock

**Fixed in batch 5.**

- **Where:** product and variant edit. **Proof:** Code.
- **Evidence:** `ADM/products/admin-product-detail.component.ts:595`; `SVC/AdminProductService.cs:229-233`; `SVC/AdminProductVariantService.cs:354`.
- **Impact:** units sold while the page is open return to stock when staff save any change.
- **Fix:** send stock only when edited, and reject the save if it changed meanwhile.
- **Effort:** M. **Changes:** API; DB if a version column is used.

### 4.3 High: customer screens

<a id="cus-01"></a>
#### CUS-01. Everyone is signed out after an hour

**Fixed in batch 2.**
- **Where:** all signed-in screens, customer and admin. **Proof:** Ran in the browser and in a small test. The renewal request is never sent, although the server accepts it.
- **Evidence:** `FE/core/services/auth.service.ts:63-66, 256` renews the session while the service is still being created; `FE/core/interceptors/auth.interceptor.ts:9` then asks for the same service and fails (`NG0200`, circular dependency). The failure is treated as "session expired".
- **Impact:** a customer or staff member who opens or reloads the site more than 60 minutes after sign-in is signed out. The intended limit is 7 days.
- **Fix:** start the renewal after the service is ready.
- **Effort:** S. **Changes:** none.

<a id="cus-02"></a>
#### CUS-02. Flash price is shown, the normal price is charged

**Fixed in batch 7.**
- **Where:** shop, home, offers, wishlist, product page. **Proof:** Ran. The card showed AED 30, the cart charged AED 47, and the product page showed only AED 47.
- **Evidence:** `FE/core/utils/product-card-pricing.ts:12-37`; `FE/features/catalogue/shop-page.component.ts:222`; `SVC/CartService.cs:84-91, 1085-1106`. Only the flash sale page sends the sale reference.
- **Impact:** customers pay more than advertised.
- **Fix:** let the cart find the active flash price itself, and show it on the product page.
- **Effort:** M. **Changes:** API, Rule.

<a id="cus-03"></a>
#### CUS-03. Service offers are shown but never applied

**Fixed in batch 7.**
- **Where:** service detail and checkout. **Proof:** Ran. The page showed AED 0.00 (100% offer); checkout asked for AED 99, with AED 49.50 due now.
- **Evidence:** `FE/features/services/service-detail.component.html:93, 111` link to checkout without the offer; `SVC/ServiceCheckoutService.cs:314-329` applies it only when given.
- **Impact:** every service offer is advertised at a price the customer does not get.
- **Fix:** apply the best active offer on the server.
- **Effort:** S. **Changes:** Rule.

<a id="cus-04"></a>
#### CUS-04. Company accounts cannot check out

**Fixed in batch 9.**

- **Where:** checkout. **Proof:** Ran ([screenshot](evidence/company-checkout-refused.jpg)): "This payment method is not available."
- **Evidence:** the server allows only COD for companies (`SVC/CheckoutService.cs:180-197`); the page removes COD and offers card (`FE/features/checkout/checkout-page.component.ts:331-339`).
- **Impact:** no company can place an order online.
- **Fix:** show COD (or "pay on invoice") when it is the only method.
- **Effort:** S. **Changes:** Rule (wording).

<a id="cus-05"></a>
#### CUS-05. Enter in the address field places the order; quick repeats create several

**Fixed in batch 9.**

- **Where:** checkout. **Proof:** Ran. Enter in "Street address" created the order and skipped the payment and review steps. Three submits in the same moment sent three order requests.
- **Evidence:** `FE/features/checkout/checkout-page.component.html:115, 265, 406`; `.ts:528-536`. The server has no duplicate-order check.
- **Impact:** accidental and duplicate orders.
- **Fix:** make Enter go to the next step, block repeats, and add a one-time order key on the server.
- **Effort:** S (page), M (server key). **Changes:** API and DB for the key.

#### CUS-06. Unpaid and cancelled orders say "Order confirmed"

**Fixed in batch 9.**

- **Where:** order confirmation. **Proof:** Ran for a pending and a cancelled order.
- **Evidence:** `FE/features/orders/order-confirmation.component.html:14-17`.
- **Impact:** a customer whose payment failed sees a green tick and leaves. There is no way to pay again.
- **Fix:** show paid, pending, failed and cancelled separately. "Pay again" is feature 1.
- **Effort:** S. **Changes:** none.

#### CUS-07. Dark mode is unreadable on many customer screens

**Fixed in batch 12.**
- **Where:** confirmation, track order, account, orders, returns, subscriptions, forgot and reset password, blog, flash sales, combos, service detail, bottom bar. **Proof:** Ran ([screenshot](evidence/dark-mode-unreadable.jpg)). Contrast is as low as 1.08:1; the target is 4.5:1.
- **Evidence:** fixed `background: #fff` in component styles, for example `account-shell`, `my-orders`, `order-confirmation`, `order-tracking`, `blog-list`, `combo-offer-detail` and `customer-bottom-nav`.
- **Impact:** order numbers, totals and form labels cannot be read.
- **Fix:** use the surface tokens. Keep white only behind product photos.
- **Effort:** M. **Changes:** none.

#### CUS-08. Some in-stock variants cannot be selected

**Fixed in batch 13.**
- **Where:** product page with two or more options. **Proof:** Code.
- **Evidence:** `FE/features/catalogue/product-detail.component.ts:444-448, 495-507`.
- **Impact:** if only Chocolate/1 kg and Vanilla/2 kg are in stock, a customer on the first cannot reach the second.
- **Fix:** keep options clickable and switch to a valid match.
- **Effort:** M. **Changes:** none.

#### CUS-09. A short connection problem signs the customer out

**Fixed in batch 2.**
- **Where:** all signed-in screens. **Proof:** Code.
- **Evidence:** `FE/core/services/auth.service.ts:256`; `FE/core/interceptors/auth.interceptor.ts:31-35`.
- **Impact:** any failed renewal, including no signal or a server restart, deletes the session.
- **Fix:** sign out only when the server rejects the session. Do this together with CUS-01.
- **Effort:** S. **Changes:** none.

#### CUS-10. Combos can show "in stock" but refuse to be added

**Fixed in batch 7.**
- **Where:** combos. **Proof:** Ran. None of the combos in the copied data had a "required" item, and adding one answered "This combo is sold out".
- **Evidence:** `SVC/ComboOfferService.cs:179-194`.
- **Impact:** if live data is the same, no combo can be bought.
- **Fix:** use one rule for display and adding, and treat a combo with nothing marked as "all required".
- **Effort:** S. **Changes:** Rule, and perhaps a data correction.

### 4.4 High: admin

<a id="adm-02"></a>
#### ADM-02. Search on orders and products always fails

**Fixed in batch 3.**

- **Where:** both lists, quick search, and the product pickers in flash sale, combo and promo forms. **Proof:** Ran (400 with a database error message).
- **Evidence:** `SVC/AdminOrderService.cs:319`; `SVC/AdminProductService.cs:828`.
- **Impact:** staff cannot search, and cannot find products to add to offers.
- **Fix:** compare numbers as numbers.
- **Effort:** S. **Changes:** none.

#### ADM-03. Moving between two records keeps the first one on screen

**Fixed in batch 8.**
- **Where:** order, return, product, service purchase and other edit pages. **Proof:** Ran for orders: the address said 444, the page still showed order 453.
- **Evidence:** `ADM/orders/admin-order-detail.component.ts:128-137`, with the same pattern in the other detail pages.
- **Impact:** staff can ship, cancel or refund the wrong order.
- **Fix:** reload when the number in the address changes.
- **Effort:** M. **Changes:** none.

#### ADM-04. Adding a product to a flash sale breaks the edit page

**Fixed in batch 3.**

- **Where:** flash sale edit. **Proof:** Code. ADM-02 blocked the live test.
- **Evidence:** `ADM/flash-sales/admin-flash-sale-form.component.ts:288-290`; `API/Features/Admin/AdminFlashSaleEndpoints.cs:179-203`. Names and quantities also use the wrong field names.
- **Impact:** the product is saved but the list stops displaying.
- **Fix:** add the returned item to the list and correct the field names.
- **Effort:** S. **Changes:** none.

#### ADM-05. Offers and codes stop at the start of their last day

**Fixed in batch 7.**
- **Where:** promo, flash sale, combo and service offer forms. **Proof:** Ran for a promo code: "expired" on its last day.
- **Evidence:** `ADM/promo-codes/admin-promo-form.component.ts:335-336`, `ADM/flash-sales/admin-flash-sale-form.component.ts:374-376`, `SVC/PromoCodeService.cs:44`, and the same in the other two.
- **Impact:** every campaign loses a day, and one-day campaigns cannot be created.
- **Fix:** treat the end date as the end of that UAE day.
- **Effort:** S. **Changes:** API, Rule.

#### ADM-06. "Revenue today" counts unpaid and cancelled orders

**Fixed in batch 8.**
- **Where:** dashboard. **Proof:** Ran. It showed AED 4,045; paid orders came to AED 1,697.
- **Evidence:** `SVC/AdminDashboardService.cs:36-39`.
- **Impact:** decisions are based on wrong sales figures.
- **Fix:** agree the definition (question 6) and label it.
- **Effort:** S. **Changes:** API, Rule.

#### ADM-07. Paid orders waiting for work are not counted

**Fixed in batch 8.**
- **Where:** menu badge and dashboard. **Proof:** Code.
- **Evidence:** `SVC/PaymentService.cs:1124-1140`; `ADM/admin-shell.component.ts:251`; `ADM/dashboard/admin-dashboard.component.ts:91, 157`.
- **Impact:** abandoned orders raise the badge; paid orders do not.
- **Fix:** add a "ready to process" count.
- **Effort:** S. **Changes:** API, Rule.

#### ADM-08. Saving a product discards unsaved variant edits

**Fixed in batch 14.**

- **Where:** product edit. **Proof:** Code.
- **Evidence:** `ADM/products/admin-product-detail.component.ts:149-160, 575-606`.
- **Impact:** staff change prices and stock in the grid, press Save, see "Saved", and the changes are gone.
- **Fix:** save the grid with the product, and warn about unsaved rows.
- **Effort:** M. **Changes:** API (extra variant fields).

#### ADM-09. The users screen shows only 200 people

**Fixed in batch 14.**

- **Where:** users. **Proof:** Code.
- **Evidence:** `SVC/AdminUserService.cs:25-28`, sorted from Z to A.
- **Impact:** past 200 accounts, some users (including staff) cannot be found or deactivated.
- **Fix:** add paging and search on the server.
- **Effort:** M. **Changes:** API.

#### ADM-34. Editing a blog post deletes its bullet lists

**Found while checking batch 8. Fixed on its own after it.**
- **Severity:** High. **Where:** blog form, both languages. **Proof:** Ran for opening a post; Code for saving it. All 16 posts in the test copy have lists. Of the list items in the Arabic or English text shown first, the editor kept 0 of 4 in post 1, 5 of 29 in post 2 and 2 of 17 in post 3.
- **Evidence:** `FE/shared/components/rich-text-editor/rich-text-editor.component.ts` puts the saved HTML straight into the editor, and Quill drops normal `<ul>` lists that way.
- **Impact:** up to about 30% of a post's text disappears when the text is edited and saved. Until batch 8 it also happened when only the title was changed.
- **Fix:** load the text through Quill's own HTML converter, with a test on lists. **Effort:** S. **Changes:** none.

#### ADM-35. New brands and combo offers cannot be saved

**Found and fixed in batch 16.**
- **Where:** new brand, new combo offer, adding a product to a combo offer. **Proof:** Ran. All three ended in an unexpected error on a database with the live structure.
- **Evidence:** the live tables insist on a creation date and do not fill it in themselves, and the API did not know that column. New products did get a date, but one in the year 1.
- **Impact:** staff cannot add a brand or set up a combo in the new admin. This was missed in phase 1 and in batch 14: the forms were opened, but no new record was saved, and the tests built their database from the code.
- **Fix:** the API fills in the date. A test now compares the API with every column the live database insists on.
- **Effort:** S. **Changes:** none.

#### SEC-02. Employees can refund, change prices and export all customers

**Fixed in batch 11.**
- **Where:** orders and returns. **Proof:** Ran for forced cancel and the full order export; Code for the rest.
- **Evidence:** `API/Features/Admin/AdminReturnEndpoints.cs:230`; `API/Features/Admin/AdminOrderEndpoints.cs:61, 358, 390, 481`.
- **Impact:** any staff account can move money and take the customer list.
- **Fix:** limit these to Admin if you agree (question 5).
- **Effort:** S. **Changes:** Rule (permissions).

### 4.5 Medium

| ID | Where | Finding and impact | Proof and evidence | Fix | Effort | Changes |
|---|---|---|---|---|---|---|
| SEC-03 | Logout | **Fixed in batch 2.** Logout does not end the session on the server; a copied session keeps working for up to 7 days | Ran: logout answered 401, renewal still worked. `FE/core/interceptors/auth.interceptor.ts:6`; `API/Features/Auth/ProfileEndpoints.cs:14-18` | Accept logout with the renewal key only | S | API |
| SEC-04 | Password change and reset | **Fixed in batch 2.** Other devices stay signed in after a password change | Ran for change; Code for reset. `SVC/AuthService.cs:300-329` | End other sessions | S | none |
| SEC-05 | Session renewal | **Fixed in batch 2.** A reused, already replaced session key raises no alarm | Code. `SVC/AuthService.cs:196-216` | Cancel the whole session chain on reuse | M | none |
| SEC-06 | All limits | **Fixed in batch 11.** Request limits can be bypassed with a made-up address header; behind the Node proxy all shoppers may share one limit | Ran locally. `API/Program.cs:205-210`; `frontend/src/server-proxy.ts:28` | Trust only known proxies | S | none |
| SEC-07 | API errors | **Fixed in batch 11.** Database and gateway text reaches the public, including the start of the merchant key when payment is misconfigured | Ran. `API/Program.cs:234-242`; `API/Features/Checkout/CheckoutEndpoints.cs:200-203`; `backend/src/IdealWeightNutrition.Utility/GeideaHelper.cs:580-586` | Safe messages plus a reference number | M | API |
| SEC-08 | Admin image upload | **Fixed in batch 11.** An edited image path can delete files outside the image folder (Admin only) | Code. `backend/src/IdealWeightNutrition.Infrastructure/Storage/LegacyImageStorage.cs:67-76` | Check the path stays inside the folder | S | none |
| SEC-09 | CSV exports | **Fixed in batch 11.** A customer name starting with "=" runs as a formula in Excel | Code. `SVC/AdminOrderService.cs:333`; `SVC/NewsletterService.cs:123-141`; `FE/shared/ui/ui-data-table.component.ts:863-866` | One safe CSV writer | S | none |
| SEC-10 | Store and API | **Fixed in batch 11.** No content security policy, while session keys sit in browser storage. No script-injection route was found | Ran (API headers); Code. `frontend/deploy/smarterasp/web.config:271-274` | Add a policy; later move the renewal key to a protected cookie | M | API later |
| SEC-11 | Git | **Fixed in batch 1. The key is not in the live database (checked on 28 December 2026).** A data-protection key and two log files are tracked | `API/DataProtection-Keys/key-e820cc9c-….xml`, `API/logs/log-20261124.txt`, `log-20261201.txt` | Remove, ignore, replace the key (see SUS-04) | S | none |
| PAY-11 | Return request | **Fixed in batch 10.** The same line can be sent twice: bought 2, returned 4, refund AED 716 | Ran. `SVC/ReturnService.cs:65-83` | Add up quantities per line | S | none |
| PAY-12 | Returns | **Fixed in batch 10.** The refund amount ignores the promo discount | Code. `SVC/ReturnService.cs:77-99` | Spread the discount across lines | S | Rule |
| PAY-13 | Returns | **Fixed in batch 10.** A rejected return leaves the order stuck; the customer cannot ask again | Ran. `SVC/ReturnService.cs:226-252` | Restore the earlier status | S | Rule |
| PAY-14 | Returns | **Fixed in batch 10.** The 14-day window counts from shipping, not delivery; two parallel requests can open two returns | Code. `SVC/ReturnEligibility.cs:16`; `SVC/ReturnService.cs:370-382` | Store the delivery date; allow one open return | M | DB, Rule |
| PAY-15 | Returns | **Fixed in batch 10.** If stock cannot be restored, nothing is logged | Code. `SVC/ReturnService.cs:297-304` | Do both together; log failures | S | none |
| PAY-16 | Refund | **Fixed in batch 4.** A full refund does not return stock or the promo use | Code. `SVC/AdminOrderService.cs:794-800` | Restore before shipping, otherwise ask | S | Rule |
| PAY-17 | COD orders | **Fixed in batch 6.** Payment never becomes "Paid" after delivery, so they cannot be refunded in the admin | Ran. `SVC/AdminOrderService.cs:417-428, 712` | Add "Cash collected" | S | API, Rule |
| PAY-18 | Order items | **Fixed in batch 4.** Items can be edited on paid, shipped or refunded orders; total and stock no longer match | Code. `SVC/AdminOrderService.cs:656-700` | Allow only before payment and shipping | S | Rule |
| PAY-19 | Promo limits | **Fixed in batch 7.** Several unpaid orders can hold the same one-use code, then all be paid | Code. `SVC/PromoCodeService.cs:47-113` | Reserve the use when the order is placed | M | DB, Rule |
| PAY-20 | Flash price in cart | **Fixed in batch 7.** After a sale ends the cart still shows the sale price, then checkout refuses the order. A corrected flash price is ignored for existing carts | Ran (ended sale); Code (corrected price). `SVC/CartService.cs:694-698`; `SVC/InventoryService.cs:111-125` | Re-read the price on every cart load and tell the customer | S | Rule |
| PAY-21 | Service purchases | **Fixed in batch 16.** The discount is subtracted twice in VAT and totals; the full amount shows as "paid" while still pending | Code. `SVC/AdminServicePurchaseService.cs:113-115, 267-271`; `SVC/ServiceCheckoutService.cs:209-214` | Use the net total; set the paid amount on payment | S | API |
| PAY-22 | Reports | **Fixed in batch 16.** VAT in the order export differs from the invoice; the profit export ignores discounts and hides products without a cost | Code. `SVC/AdminOrderService.cs:112-168, 325-331` | One shared calculation | M | Rule |
| PAY-28 | Service payments | **Found and fixed in batch 16.** After a declined payment the promo code stays used. A purchase that was cancelled because the payment was late stays cancelled when the payment does arrive | Ran in tests. `backend/src/IdealWeightNutrition.Infrastructure/Payments/ServicePurchasePayments.cs` | Give the use back; make the paid purchase active again | S | Rule |
| PAY-29 | Tabby refund and cancel | **Found and fixed in batch 16; still needs one real refund.** Both used the wrong key, the refund left out a required reference, and the cancel address is not in Tabby's documentation. Staff could probably never refund or cancel a Tabby order from the admin, in the old site neither | Code, and Tabby's documentation: [refund](https://docs.tabby.ai/api-reference/payments/refund-a-payment), [close](https://docs.tabby.ai/api-reference/payments/close-a-payment). `backend/src/IdealWeightNutrition.Infrastructure/Payments/TabbyPayments.cs` | Follow the documentation | M | none |
| PAY-30 | Orders of the old site | **Script ready since 28 December 2026, not run yet (section 9).** Ten orders from December 2025 and January 2026 carry the gateway's own word as payment status ("CLOSED", "approved", "authorised", "fully_refunded", "Success"). The new admin does not know these words. The orders cannot be shipped or refunded, are missing from the profit file, and can be force-cancelled as if nobody had paid | Counted in the live data of 28 December 2026; ran on the test copy with "CLOSED". `SVC/OrderRules.cs` | One small script that translates the words: `backend/sql/2026-12-old-payment-words.sql` | S | DB (data) |
| PAY-31 | Tamara payments | **Fixed on 28 December 2026 (section 9).** Before: (1) An order counts as paid as soon as the customer has finished at Tamara. The shop then asks Tamara to confirm the payment, but does not look at the answer. If Tamara does not confirm, the order says "Paid", the customer gets the email, and Tamara ends the payment after 72 hours. The old site does the same; orders 116 and 124 look like this. (2) Staff can then neither ship, refund nor cancel such an order | Ran with a stand-in for Tamara that could not confirm; Tamara's [list of states](https://docs.tamara.co/docs/online-order-status-flow) and [confirmation call](https://docs.tamara.co/reference/authoriseorder). `backend/src/IdealWeightNutrition.Infrastructure/Payments/TamaraPayments.cs:176-180`; `SVC/OrderGateway.cs:139-161` | Count the order as paid only when Tamara has confirmed; until then it waits and is asked again. Let staff cancel when Tamara has declined or ended the payment, as for Tabby | S | Rule |
| CUS-11 | Floating call button | **Fixed in batch 3.** It opens `/true`, which is the 404 page | Ran. `FE/shared/contact-floating/contact-floating.component.html:1-4` | Use the call link value | S | none |
| CUS-12 | Phones, most pages | **Fixed in batch 13.** Call and WhatsApp buttons cover totals, fields and payment choices | Ran ([screenshot](evidence/floating-buttons-cover-checkout.jpg)) | Hide in checkout and account; one smaller button elsewhere | S | none |
| CUS-13 | Checkout | **Fixed in batch 9.** If delivery cannot be calculated it shows AED 0; fast city changes can apply the wrong areas | Code; AED 0.00 seen during a simulated outage. `FE/features/checkout/checkout-page.component.ts:223-225, 293-323` | Say "not calculated", block the order, cancel old requests | S | none |
| CUS-14 | Checkout | **Fixed in batch 9.** Refresh clears everything typed. Browser Back leaves checkout instead of going to the previous step | Ran. `FE/features/checkout/checkout-page.component.ts:149-153, 273-290` | Keep a draft; put the step in the address | M | none |
| CUS-15 | Guest order | **Fixed in batch 9.** A guest whose email is linked to an account gets "no access" right after paying | Code. `SVC/OrderAccessTokenService.cs`; `checkout-page.component.ts:615` | Show the order number and a sign-in link | M | API |
| CUS-16 | Account lists, offers | **Fixed in batch 13.** When loading fails they say "none yet", so orders appear lost | Ran for orders, subscriptions, returns. `FE/features/account/my-orders.component.ts:123`, `my-subscriptions.component.ts:65`, `FE/features/returns/my-returns.component.ts:55` | Error message with Retry | S | none |
| CUS-17 | Product, combo, flash, service, blog detail | **Fixed in batch 13.** Any failure says "not found", with no Retry | Code. `FE/features/catalogue/product-detail.component.ts:359-363` | Separate "missing" from "failed" | M | none |
| CUS-18 | Product page, shop | **Fixed in batch 13.** A slow answer can replace the newer product or filter result | Code. `product-detail.component.ts:305-315`; `shop-page.component.ts:509-517` | Cancel the older request | S | none |
| CUS-19 | Add to cart, wishlist | **Fixed in batch 13.** Failures are silent or shown with a success tick; wishlist does nothing when signed out | Code. `shop-page.component.ts:202, 222-225`; `product-detail.component.html:221-224` | Show the reason; send guests to sign in | S | none |
| CUS-20 | Cart page | **Fixed in batch 13.** Update errors are hidden, out-of-stock lines say "limited stock", and Clear has no confirmation | Code. `FE/features/cart/cart-page.component.ts:187-246`, `.html:101-104` | Show reasons, block checkout, add Undo | S | none |
| CUS-21 | Cart drawer | **Fixed in batch 13.** Combo links open a missing product; a failed load says "empty"; "Subtotal" shows the total | Code. `FE/features/cart/cart-drawer.component.ts:50-56, 83-90, 127` | Correct links and states | S | none |
| CUS-22 | Guest cart | **Already fixed in batch 7; test added in batch 13.** A combo shows the wrong price until the page reloads | Code. `SVC/CartService.cs:580-587` | Pass the combo reference | S | none |
| CUS-23 | Order again | **Fixed in batch 13.** Combo lines are added as a single product | Code. `FE/features/account/my-orders.component.ts:60-65` | Support combos or say they were skipped | S | API |
| CUS-24 | Logout | **Fixed in batch 2.** The previous customer's cart stays visible | Code. `FE/core/services/auth.service.ts:175-226` | Clear the cart | S | none |
| CUS-25 | Track order | **Fixed in batch 13.** A failed request says "sent"; the number starts as 0 | Code; 0 seen on screen. `FE/features/orders/order-tracking.component.ts:33, 88-91` | Show the error; start empty | S | none |
| CUS-26 | Sign-up, Google sign-in | **Fixed in batch 13.** The page the shopper came from is lost, so checkout is abandoned | Code. `FE/features/auth/register.component.ts:119`; `auth.service.ts:208-213` | Carry the return page | S | none |
| CUS-27 | Sign-in and sign-up forms | **Fixed in batch 13.** The button is disabled without a reason; password rules are not fully stated; a changed email stays "verified" | Code. `FE/features/auth/login.component.ts:81`, `register.component.ts:32, 84-90` | Field messages and visible rules | S | none |
| CUS-28 | Arabic pages | **Fixed in batch 13; names that batch 13 had missed, on 28 December 2026.** Dates are in English. Product names stay English in wishlist, orders, returns, flash sales and combos | Ran. No Arabic title in `backend/src/IdealWeightNutrition.Contracts/Orders/OrderContracts.cs:9` and similar | One date format helper; add Arabic names | M | API |
| CUS-29 | Quick view | **Fixed in batch 13.** Keyboard focus stays behind the window, so keyboard and screen-reader users are lost. Other dialogs tested work | Ran. `FE/shared/ui/ui-modal.component.ts`: the window moves itself in the page after taking focus | Move it first, then set focus | S | none |
| CUS-30 | Contrast, both themes | **Fixed in batch 12.** Light grey text 2.54:1, "Only 2 left" 4.15:1, step labels 2.33:1, brand tag 4.29:1. Target is 4.5:1 | Ran. `ink-400` token and badge colours | Darken the tokens | S | none |
| CUS-31 | Shop, 320 px, Arabic | **Fixed in batch 13.** The page scrolls sideways by 5 to 32 px | Ran. The exact element was not isolated | Let the toolbar wrap | S | none |
| CUS-32 | Bought together | **Fixed in batch 13.** If one item fails, the others stay in the cart and a retry duplicates them | Code. `FE/features/catalogue/product-bought-together.component.ts:183-195` | Report what was added | S | none |
| ADM-10 | Reviews | **Fixed with batch 11.** Employees see it in the menu but always get "no permission" | Ran. `ADM/admin.routes.ts:72-76`; `API/Features/Admin/AdminReviewEndpoints.cs:22` | Give access or hide it | S | Rule |
| ADM-11 | Orders list | **Fixed in batch 8.** The "Approved" payment filter finds nothing; Paid and others are missing; the tab count and rows differ | Code. `ADM/orders/admin-orders.component.ts:34, 90` | Use the real statuses | S | API |
| ADM-12 | Combo and flash lists | **Fixed in batch 3.** Every combo says "Out of stock" and the item count is "—" | Ran. `ADM/combo-offers/admin-combo-offers.component.html:49-51` | Match the field names | S | API |
| ADM-13 | Flash sale, combo edit | **Fixed in batch 3.** Removed products come back after reload and cannot be added again | Code. `SVC/AdminFlashSaleService.cs:254-257`; `SVC/AdminComboOfferService.cs:365-368` | Leave out deleted items | S | API |
| ADM-14 | Flash sale, combo edit | **Fixed in batch 14.** No way to choose a variant | Code. `admin-flash-sale-form.component.ts:274-284` | Add a variant picker | M | none |
| ADM-15 | Tables | **Fixed in batch 14.** Bulk actions affect only the current page; sorting covers one page; older answers can replace newer ones | Code. `FE/shared/ui/ui-data-table.component.ts:716-732, 791-834` | Clear selection on page change; sort on the server; cancel old requests | M | API |
| ADM-16 | Reviews, newsletter | **Fixed in batch 14.** Only the first 200 and 500 records are shown, without saying so | Code. `SVC/ReviewService.cs:254`; `SVC/NewsletterService.cs` | Server paging | M | API |
| ADM-17 | Variants | **Fixed in batch 14.** "Generate" and "Convert" drop unsaved edits; converting sets stock to 0 without warning; the badge shows the parent's stock | Code. `ADM/products/admin-product-detail.component.ts:309-330, 450-458` | Confirm and explain; show the variant total | S | API |
| ADM-18 | "Notify subscribers" | **Fixed in batch 14.** Sends at once, before products are added and even if the sale is off; there is no unsubscribe link, and failed emails are not recorded | Code. `SVC/AdminFlashSaleService.cs:84-112, 274-284` | A separate "Send announcement" that runs in the background | M | API, DB, Rule |
| ADM-19 | Load failures | **Fixed in batch 14.** List pages show the error and "none found" together. Dashboard, detail and edit pages have no Retry | Ran | Hide the empty message on error; add Retry | S | none |
| ADM-20 | Save and delete messages | **Fixed in batch 14.** The server's reason is replaced by "Action failed"; some deletes only hide the record and cannot be undone | Code. `ADM/promo-codes/admin-promo-codes.component.ts:188-191`; `SVC/AdminCatalogueService.cs:122-201` | Show the reason; add Restore | M | API |
| ADM-21 | Side panels | **Fixed in batch 14.** Closing a half-filled panel gives no warning | Code. `ADM/catalogue/admin-categories.component.html:14-21` | Ask before closing | S | none |
| ADM-22 | Blog | **Fixed in batch 14.** A hidden post disappears after reload and cannot be restored | Code. `FE/core/services/admin-blog.service.ts` | Add a Hidden tab | S | none |
| ADM-23 | Services, service offers | **Fixed in batch 14.** On/off gives no message; ended offers still say "Active" | Code. `ADM/services/admin-services.component.ts:72-93` | Messages and correct status | S | none |
| ADM-24 | Service purchase | **Fixed in batch 14.** Payment status is free text; a typo makes a paid customer unpaid | Code. `SVC/AdminServicePurchaseService.cs:162-167` | Drop-down, server check, confirmation | S | API |
| ADM-25 | New user | **Fixed in batch 14.** The role starts as Admin and role changes are not confirmed | Code. `ADM/users/admin-users.component.ts:206-223` | Start as Employee; confirm | S | none |
| ADM-26 | Video banner, theme | **Fixed in batch 14.** Delete has no confirmation; the load error mentions orders; a failed theme load says "none" | Code. `ADM/video-banner/admin-video-banner.component.ts:47-129` | Confirm; correct texts | S | none |
| ADM-27 | Contrast | **Fixed in batch 12.** Menu headings and hints 2.54:1 in light mode; danger-zone text 2.43:1 and step labels 1.31:1 in dark | Ran | Adjust the tokens | S | none |
| ADM-28 | Stock notifications | **Fixed in batch 14.** Product links send Employees back to Orders | Code. `ADM/stock-notifications/admin-stock-notifications.component.html:34-35` | Plain text for Employees | S | none |
| PRF-02 | Home, shop, wishlist | **Fixed in batch 15.** Home downloads about 7 to 9 MB, shop 3 to 4 MB, wishlist 5 MB | Ran | Resize images, use WebP/AVIF, load lower sections later | M | none |
| PRF-03 | Cart, checkout, account, sign-in | **Fixed in batch 15.** The page jumps while loading (layout shift often 0.4 to 1.0; target 0.1). Server-rendered product pages are fine; home and shop reach 0.12 to 0.15 | Ran | Reserve space while loading | M | none |
| PRF-04 | First load | **Partly fixed in batch 15.** The initial bundle is 1.00 MB against a 500 kB target; four page styles exceed 12 kB | Build output | Split admin and heavy parts; trim CSS | M | none |
| PRF-05 | Catalogue | **Fixed in batch 15.** Price, stock, brand and category edits appear minutes late | Code. `SVC/CatalogueService.cs:205-269` | Clear the cache on save | M | none |
| PRF-06 | Service purchases | **Fixed in batch 15.** The list and statistics load the whole table | Code. `SVC/AdminServicePurchaseService.cs:27-35, 139-179` | Page in the database | M | none |
| PRF-07 | Back-in-stock emails | **Fixed in batch 15.** If the oldest 200 requests are still out of stock, newer ones are never reached | Code. `SVC/StockNotificationFulfillmentService.cs:58-123` | Filter by stock first; save after each email | S | none |
| SEO-01 | Missing pages | **Fixed in batch 15 for Node hosting.** Missing products, posts and pages answer 200 instead of 404 (they are marked noindex) | Ran. `frontend/src/server.ts:68-80` | Send 404 on Node; static hosting is limited | M | none |
| SEO-02 | English visitors | **Fixed in batch 15.** Returning English visitors first see Arabic text in the wrong direction | Code. `frontend/src/index.html` | Send them to the English address | M | none |
| QLT-01 | Validation | **Fixed in batch 16.** Only four request validators exist, all for sign-in | Code. `backend/src/IdealWeightNutrition.Application/Features/Auth/Validators/AuthValidators.cs` | Add validators, starting with checkout | M | API |
| QLT-02 | Tests | **Fixed in batch 16.** Most money and stock flows have no tests (section 5) | Ran | Add with each fix | M | none |
| QLT-07 | Arabic | **Found and fixed in batch 16.** About 70 sentences from the API and all notifications in the bell were in English only | Ran. `FE/core/i18n/api-messages.ts` | Add them; a test that finds missing ones | M | none |
| QLT-08 | No connection | **Found and fixed in batch 16.** Forms in the shop and the admin showed the browser's own English "Failed to fetch"; "Forgot password" said the email was sent although it was not | Ran. `FE/core/utils/api-error.ts` | Use each screen's own words | S | none |

### 4.6 Low

| ID | Where | Finding | Evidence | Fix | Effort | Changes |
|---|---|---|---|---|---|---|
| SEC-12 | Checkout email check | **Fixed in batch 11.** Shows whether an email has an account; login also reveals locked accounts | Ran. `API/Features/Checkout/CheckoutEndpoints.cs:122`; `SVC/AuthService.cs:54-68` | Neutral answers | S | API |
| SEC-13 | API docs | **Fixed in batch 11.** Swagger is open to the public | Ran. `API/Program.cs:298` | Turn off in production | S | none |
| SEC-14 | Staff roles | **Fixed in batch 11.** A removed role keeps working for up to 60 minutes | `API/appsettings.Production.json:14` | Shorter sessions for staff | S | none |
| SEC-15 | Limits | **Fixed in batch 11.** Promo, renewal, order and return calls have only the general limit | `API/Http/RateLimitingExtensions.cs:23` | Set specific limits | S | none |
| SEC-16 | Newsletter | **Fixed in batch 11.** Anyone can check or unsubscribe any address; status checks use up the sign-up limit | `API/Features/Newsletter/NewsletterEndpoints.cs:135, 201` | Signed link; separate limit | S | API |
| SEC-17 | Google sign-in | **Fixed in batch 11.** The one-time code is not tied to the browser | `API/Authorization/ExternalAuthEndpointExtensions.cs:73` | Tie it to a cookie | S | none |
| SEC-18 | Service payment status | **Fixed in batch 11.** Readable by number (status only) | `API/Features/Services/ServiceCheckoutEndpoints.cs:182` | Check the owner | S | API |
| SEC-19 | Notifications | **Fixed in batch 11.** Any signed-in user can join the admin group; nothing is sent to it today | `API/Hubs/NotificationHub.cs:20` | Check the role | S | none |
| SEC-20 | Uploads | **Fixed in batch 11.** Only the file extension is checked; the old file is deleted before the new one is accepted | `backend/src/IdealWeightNutrition.Infrastructure/Storage/LegacyImageStorage.cs:42-61` | Check the content; swap after success | S | none |
| SEC-21 | Logs | **Fixed in batch 11.** Customer emails are logged; Development logs whole emails | `SVC/SmtpEmailService.cs:32-118` | Mask | S | none |
| SEC-22 | Reviews | **Fixed in batch 11.** A reviewer's email can appear as the public name | `SVC/ReviewService.cs:234, 342` | Mask it | S | none |
| SEC-23 | Publishing | A publish on your computer also packs `appsettings.Development.local.json`, with the payment, email and Google keys. The live server does not need this file | Ran `dotnet publish`. `backend/src/IdealWeightNutrition.Api/IdealWeightNutrition.Api.csproj` | Leave the file out when publishing; until then, delete it before uploading | S | none |
| PAY-23 | Money type | **Fixed in batch 16, except the last step on the live database (a script, see section 9).** Order money is stored as `double`; service percentages are not rounded | `SVC/ServiceCheckoutService.cs:326-360` | Use `decimal`; round to 2 places | L | DB |
| PAY-24 | Order emails | **Fixed in batch 16.** "New Order Received" goes out before payment; a resent link says "confirmed" for cancelled orders | `SVC/CheckoutService.cs:414`; `SVC/OrderService.cs:155` | Send after payment; neutral wording | S | Rule |
| PAY-25 | Offer prices | **Fixed in batch 16.** Flash and combo prices can be higher than the normal price | `SVC/AdminFlashSaleService.cs:140`; `SVC/AdminComboOfferService.cs:326` | Warn staff | S | Rule |
| PAY-26 | Service offers | **Fixed in batch 16.** An offer linked to a promo code applies without the code | `SVC/ServiceCheckoutService.cs:314-329` | Confirm the rule | S | Rule |
| CUS-33 | Touch targets | **Fixed in batch 13.** Several are under 44 px: drawer buttons 30 to 38, dialog close 40, footer links 22 to 32 high | Ran | Enlarge | S | none |
| CUS-34 | Shop | **Fixed in batch 13.** Two sort controls on desktop | `FE/features/catalogue/shop-page.component.html:148, 185` | Keep one | S | none |
| CUS-35 | Shop | **Fixed in batch 13.** Price sort uses the parent price, not the price shown | `SVC/CatalogueService.cs:98-99` | Sort by the shown price | S | none |
| CUS-36 | Quick view | Not offered on phones; may be intended | `FE/shared/ui/ui-product-card.component.ts:63` | Your choice | S | none |
| CUS-37 | Finder | **Fixed in batch 13.** Endless placeholders if categories fail; ignores flash prices | `FE/features/finder/finder-page.component.ts:67, 142, 358` | Error state | S | none |
| CUS-38 | Arabic details | **Fixed in batch 13.** Some icons and offer-tab arrows are not mirrored; return condition is in English | `FE/features/promotions/offers-page.component.ts:130`; `FE/features/returns/return-detail.component.html:63` | Mirror; translate | S | none |
| CUS-39 | Forgot and reset password | **Fixed in batch 12.** The side panel heading is dark on dark on desktop | Ran | Use the light text token | S | none |
| CUS-40 | Navigation | **Fixed in batch 13.** Wishlist and Account both look active on the sign-in page; the account menu shows list bullets | Ran | Style fixes | S | none |
| CUS-41 | Images | **Fixed in batch 13.** Home and sign-in load photos from the old site's address | `FE/features/auth/login.component.css:53`; `FE/features/home/home-page.component.ts:181, 267` | Copy into the project | S | none |
| CUS-42 | Invoice, guest return | **Fixed in batch 13.** A failed invoice download is silent; Cancel on a guest return loses access | `FE/features/orders/order-confirmation.component.ts:108`; `FE/features/returns/request-return.component.html:225` | Message; keep the key | S | none |
| CUS-43 | Stock alerts | **Fixed in batch 13.** Refused for an out-of-stock variant when the parent has stock; signing up again sends nothing | `SVC/StockNotificationService.cs:38` | Check the variant; reset the flag | S | none |
| CUS-44 | Notifications | **Fixed in batch 13.** Customer notifications link to the admin orders page | `SVC/InAppNotificationService.cs:146` | Use the customer page | S | none |
| CUS-45 | Cart | **Fixed in batch 13.** Deleting an option silently switches the customer's cart to the cheapest variant | `SVC/AdminProductVariantService.cs:133-219` | Remove the line and say so | S | none |
| CUS-47 | Arabic pages, Arabic admin | **Fixed on 28 December 2026 (section 9).** Before: descriptions of flash sales and combo offers are always in English, although two combos and two flash sales have an Arabic text. Many admin lists and forms show the English names of products, brands, categories and services. The buttons of the text editor are read out in English | Ran; the texts were counted in the live data. `backend/src/IdealWeightNutrition.Contracts/Promotions/` | Add the Arabic texts to the answers of the API and show them | M | API |
| CUS-48 | Flash sale page | **Found and fixed on 28 December 2026.** The heart on the products did nothing | Ran. `FE/features/promotions/` | Save the product | S | none |
| CUS-49 | Forgot and reset password | The side panel asks for a photo that does not exist (`/images/auth-brand.jpg`). Customers see the plain green background | Code. `frontend/src/styles/_components.scss:603` | Add the photo or remove the line | S | none |
| CUS-50 | Cart, drawer, checkout, returns, Tabby and Tamara | **Found and fixed on 28 December 2026.** The chosen option (flavour, size) was not shown in the cart drawer, on the cart page or in the checkout, and was missing in the summary of a return, in the "order again" message, in "not enough stock" messages and in the item names sent to Tabby and Tamara. 29 products have options | Ran, reported by the owner. `SVC/CartPricing.cs` | Name the option on every step | S | API (two new optional fields) |
| CUS-46 | Content | Test products ("ewwe", "weewew"), Arabic text in English campaign fields, missing product image | Seen in the copied data | Clean up in the admin | S | DB (content) |
| ADM-29 | Arabic admin | **Fixed in batch 14.** Some statuses, roles, audit names and five server messages are in English | `ADM/service-purchases/`, `ADM/users/admin-users.component.html:35, 74`; `API/Features/Admin/AdminCompanyUserEndpoints.cs:115-162` | Translate | S | none |
| ADM-30 | Dashboard | **Fixed in batch 14.** The service purchase label, returns link and low-stock count do not match; chart colours ignore dark mode | `ADM/dashboard/admin-dashboard.component.ts:94-158` | Correct | S | none |
| ADM-31 | Navigation | **Fixed in batch 14.** The city areas breadcrumb opens a missing page; Back forgets order filters | `ADM/admin-shell.component.ts:298-314`; `ADM/orders/admin-orders.component.ts:146-154` | Correct | S | none |
| ADM-32 | Keyboard | **Fixed in batch 14.** The user menu and tabs lack labels and arrow keys | `ADM/admin-shell.component.html` | Add | S | none |
| ADM-33 | Campaign status | **Fixed in batch 14.** Uses the computer's clock, not UAE time | `FE/core/utils/campaign-status.ts:12-20` | Use the server's status | S | API |
| ADM-36 | Deleting | **Found and fixed in batch 16.** Deleting a promo code that an order or a service offer still names, or a service offer that was bought, ends in an unexpected error | Ran on the test copy with the live links. `SVC/AdminPromoCodeService.cs`; `SVC/AdminServiceOfferService.cs` | Say why it is refused | S | none |
| PRF-08 | Exports, variants | **Fixed in batch 15.** Exports load everything; variant generation has no limit; "regenerate slugs" changes live addresses | `SVC/AdminProductService.cs:315, 808`; `SVC/AdminProductVariantService.cs:292-311` | Limits and a warning | M | none |
| SEO-03 | Missing product, denied order | **Fixed in batch 15.** No main heading | Ran | Add a heading | S | none |
| QLT-03 | Large classes | **Fixed in batch 16.** PaymentService 2,229 lines, TamaraHelper 1,446, AdminOrderService 1,171, CartService 1,147; checkout styles 1,022 | Line counts | Split by gateway and task, after tests exist | L | none |
| QLT-04 | Error format | **Fixed in batch 16.** Four different formats | Endpoints | Use one | M | API |
| QLT-05 | Gateway calls | **Fixed in batch 16.** New connection per call; cannot be cancelled | `SVC/PaymentService.cs:1262` | Shared clients | M | none |
| QLT-06 | Old files | **Fixed in batch 16.** Old site files in `API/wwwroot` (BulkyBook, Identity), a "TEMPORARY" permanent-delete route, unused components and texts, 158 build warnings | `API/wwwroot/`; `SVC/AdminUserService.cs:229` | Remove after checking use | M | API |

### 4.7 Suspected: needs your input or live access

| ID | Severity if true | Suspicion | Why | What would prove it |
|---|---|---|---|---|
| SUS-01 | High | Safari and iPhone guests lose their cart | The committed settings put the store on `idealweightnutrition.ae` and the API on `ftempurl.com`; the cart needs a cookie Safari blocks. `frontend/src/environments/environment.prod.ts:3`; `API/Features/Cart/CartEndpoints.cs:32-33` | Add to cart on an iPhone on the live site |
| SUS-02 | Critical | The live sign-in key may be a placeholder from the repo | `API/appsettings.json` holds a placeholder-looking key; the docs say to replace it | Question 2 |
| SUS-03 | High | **Confirmed by Geidea's documentation and changed in batch 6; still needs one real refund.** Card refunds and voids fail on the real gateway | Our order number is sent where Geidea probably expects its own. `SVC/AdminOrderService.cs:766-769, 1010` | One sandbox refund |
| SUS-04 | High | **Not so: the live data of 28 December 2026 has a different key.** The key in git could open guest orders | See SEC-11 | Check whether it is in the live database |
| SUS-05 | Medium | Live email is sent without encryption | `Smtp:EnableSsl` is false in `API/appsettings.Production.json` | Check the live settings |
| SUS-06 | Medium | **Confirmed on the live structure. Since batch 16 the customer is told why; what should happen is question 16.** Customers with orders cannot delete their account | `SVC/AuthService.cs:372-377` | Try on a copy of the live database |
| SUS-07 | Medium | Live updates do not connect | Relative address in `environment.prod.ts:4` | Check the live browser console |
| SUS-08 | Medium | **Not so: the live database has 136 indexes and rules against double payment messages, sessions, sign-in names and links. In the data only one stock alert is there twice.** Indexes and "no duplicates" rules are missing | Not in `backend/sql` or the model | Compare with the live database |
| SUS-09 | Medium | Two open tabs can sign each other out | `FE/core/services/auth.service.ts:118-147` | Two tabs at expiry, after CUS-01 |

### 4.8 Checked and sound

- A customer, guest, employee or company cannot read someone else's order, invoice, return or purchase. The only route found is SEC-01.
- All admin routes require the right role: 47 reads were tried as every role.
- A forged card callback did nothing. Six parallel callbacks took stock once.
- One-time codes expire, are limited and work once. Cart quantities and page sizes are limited.
- Titles, descriptions, canonical links, language links, structured data, sitemap and robots rules are correct on the 14 server-rendered addresses checked.
- Shop keyboard order starts with the skip link, and all 28 stops tested had a visible focus ring.
- No sideways scrolling, except the shop at 320 px. No missing form labels, apart from the rich text editor's controls. No missing image text.
- Product and blog HTML is cleaned before display.

## 5. Tests

| Check | Result |
|---|---|
| Backend tests | 97 passed, 0 failed |
| Frontend tests | 23 passed, 0 failed |
| Production frontend build | Passes, with size warnings |

**After batch 16:** 621 backend tests, 313 of them on a real test database, and 215 frontend tests. Everything in the next line has tests now, except the route guards.

**Important flows with no tests** at the start: checkout totals, cart pricing, promo limits, combos and flash sales, stock changes, refunds, cancel and status changes, return completion, payment return addresses, sign-in and session renewal, role access, checkout screens, route guards.

## 6. Feature proposals

**What exists today:** the finder, order again, bought together, stock alerts, free-delivery meter and seasonal themes. WhatsApp is a contact link only. The database has unused tables for addresses, loyalty and push notifications. Two features of the old app have no screen in the new one: product import from Excel, and two-factor sign-in.

Ranked by customer value against effort:

| # | Feature | Problem solved | Screens | API and data | Risks | Effort |
|---|---|---|---|---|---|---|
| 1 | **Pay again** for an unpaid order | A failed payment is a lost sale | Confirmation, my orders, email | New payment attempt per order; attempt history | Needs PAY-05 and STK-01; double payment | M |
| 2 | **Saved addresses** | Typing the address every time | Account, checkout | Address calls; the table exists | City and area must stay valid | M |
| 3 | **Sales report with dates** | The dashboard shows only today, with wrong figures | Admin dashboard, reports | Report calls; indexes | Needs the revenue definition | M |
| 4 | **Low-stock and expiry report** | Running out, and stock expiring unsold | Admin products, dashboard | Sales speed per variant; expiry dates exist | Needs correct stock first | M |
| 5 | **Reorder reminder** | Customers forget to restock | Product, account, email | Days of supply per product; reminder queue | Consent; wrong estimates annoy | M |
| 6 | **Abandoned cart and unpaid order email** | Interested shoppers leave | Email, cart, admin switch | Cart email and consent; send log | Marketing consent rules | M |
| 7 | **WhatsApp order updates** | "Where is my order?" calls | Checkout opt-in, admin templates | WhatsApp Business account; message log | Cost per message, template approval, consent | L |
| 8 | **Loyalty points** | A reason to return | Account, cart, checkout, admin | Tables exist; earn, spend, expire and refund rules | Touches prices and refunds; do last | L |

**From the live data of 28 December 2026:** 150 of the 214 orders were never paid (some may be test orders). That speaks for proposals 1 and 6.

**Dropped:** gift cards (stored money, with legal and accounting work), referrals (easy to abuse until guest limits are fixed), product comparison (small value with about 40 products), automatic subscriptions (needs saved cards; the reminder covers most of it).

## 7. Plan

Each batch is one commit with tests and before/after checks. **Decision** shows what must be approved first.

| Batch | Contents | Decision | Effort |
|---|---|---|---|
| 1. Urgent privacy and payment return | SEC-01, PAY-01, SEC-11 | API change | M |
| 2. Sessions | CUS-01, CUS-09, CUS-24, SEC-03, SEC-04, SEC-05 | API change | M |
| 3. Small urgent fixes | ADM-02, PRF-01, CUS-11, ADM-04, ADM-12, ADM-13 | API change | S |
| 4. Refunds and cancel | PAY-02, PAY-03, PAY-04, PAY-10, PAY-16, PAY-18 | DB, rules | L |
| 5. Stock | STK-01 to STK-04 | DB, Q2 | L |
| 6. Payment checks | PAY-05, PAY-06, PAY-17, SUS-03 | DB, rules | M |
| 7. Offers and promos | CUS-02, CUS-03, CUS-10, PAY-07, PAY-08, PAY-09, PAY-19, PAY-20, ADM-05 | DB, Q5, rules | L |
| 8. What staff see in orders | ADM-01, ADM-03, ADM-06, ADM-07, ADM-11 | API, revenue definition | M |
| 9. Checkout | CUS-04, CUS-05, CUS-06, CUS-13, CUS-14, CUS-15 | API, DB for the order key | M |
| 10. Returns | PAY-11 to PAY-15 | DB, rules | M |
| 11. Security hardening | SEC-02, SEC-06 to SEC-10, SEC-12 to SEC-22 | Permissions | M |
| 12. Dark mode and contrast | CUS-07, CUS-30, CUS-39, ADM-27 | none | M |
| 13. Customer mobile and states | CUS-08, CUS-12, CUS-16 to CUS-23, CUS-25 to CUS-29, CUS-31 to CUS-45 | API for Arabic names | L |
| 14. Admin forms and lists | ADM-08 to ADM-10, ADM-14 to ADM-26, ADM-28 to ADM-33 | API, permissions | L |
| 15. Speed and search | PRF-02 to PRF-08, SEO-01 to SEO-03 | none | L |
| 16. Reports and clean-up | PAY-21 to PAY-26, QLT-01 to QLT-06. Found on the way: PAY-27 to PAY-29, ADM-35, ADM-36, QLT-07, QLT-08 | DB, API | L |

Batches 1 to 3 are the quickest wins. I recommend approving those first. CUS-46 is content for you to clean up in the admin.

**Still open after batch 16:** PAY-30 (the script is ready, you run it), the two small points CUS-49 and SEC-23, what happens to an account with orders (SUS-06), the suspicions that need the live site (SUS-01, 02, 05, 07, 09), one real refund at Geidea (SUS-03) and one at Tabby (PAY-29), and CUS-46.

## 8. Questions only you can answer

1. **Hosting.** Is the live site on Render (Node) or SmarterASP (static files)? This decides how urgent PRF-01 is. It also decides which proxies the API should trust (`TrustedProxies`, batch 11).
2. **Secrets.** Does the live API use its own sign-in key, different from the one in `appsettings.json`? Please answer yes or no; do not send the key.
3. **Live addresses.** Is the live API still on `ftempurl.com`? If so, please test a guest cart on an iPhone.
4. **Stock (Q2).** Should stock be reserved when the order is placed? I recommend yes, released after the payment limit.
5. **Staff.** Should Employees be able to refund, force-cancel, change prices, export customers and moderate reviews? I recommend Admin only, except reviews. (Built as recommended in batch 11.)
6. **Revenue.** Should it count paid orders plus delivered COD, minus refunds? Include delivery and VAT? (Built in batch 8: yes, with delivery and VAT included, and the dashboard says so. Easy to change.)
7. **Guest promos (Q5).** Should limits apply to guests by email? I recommend yes. (Built as "yes" in batch 7.)
8. **Offers.** Should a flash price apply wherever the product is added? Should service offers apply automatically? (Built as "yes" in batch 7.) What should an offer that is linked to a promo code do? (Built in batch 16: it applies only when that code is entered, and then replaces the code's own discount. The two service offers in the live data have no code.)
9. **Combos.** Are any items marked "required" in the live combos? (Answered by the live data of 28 December 2026: both products of combo 3 are, none in combos 1 and 2. The rule from batch 7 works for both.)
10. **Company orders.** Should companies see "Cash on delivery" or "Pay on invoice"? (Built in batch 9 as "Pay on invoice", because the code already treats these orders as paid later. It is two texts, easy to change.)
11. **Returns.** Should "Complete" send the refund automatically, or only record one made elsewhere? Should the 14 days start at delivery? (Built in batches 4 and 10: staff choose for each return whether to send the refund or record one, and the 14 days start at delivery.)
12. **Tabby and Tamara (Q3).** Should payment be captured (collected) at order time or at shipping? For Tabby, the shop never asks for it, and the old site did not either. Please check whether automatic capture is on in your Tabby account. If it is off, Tabby refuses refunds until the payment is captured, and pays you late.
13. **Return policy.** The policy page and the help page promise 48 hours after delivery (14 days only for food consulting), but the shop accepts returns for 14 days after delivery, and for 30 days after shipping while an order is not marked delivered. Which is right?
14. **Damaged goods.** Completing a return puts every item back on sale, also items the customer marked "Opened", "Damaged" or "Defective", and staff do not see that choice on the return page. Should staff choose which items go back in stock?
15. **VAT.** The invoice shows VAT on the goods, but none on the delivery charge. The profit file counts prices with VAT, and names the VAT in a line of its own. Is that right for your accountant?
16. **Deleting an account (SUS-06).** The page promises that the account and all personal data are deleted, but the database cannot delete an account with orders. What should happen? I recommend: keep the orders and invoices, and erase the name, contact details and sign-in from the account.
17. **Old orders (PAY-30).** May I translate the payment status of these ten orders with a small script? (Approved on 28 December 2026; section 9 says how to run it.) Please look up orders 116 and 124 at Tamara, and six more that the old site marked as paid and nobody shipped: 112, 113, 114, 125, 126 and 133. And 19 service purchases from January 2026 are unpaid but still active. The automatic check cannot settle them, because they do not say which gateway was used. Cancel them in the admin if they were never paid.
18. **Tamara (PAY-31).** May an order count as paid only after Tamara has confirmed the payment, and may staff cancel an order whose payment Tamara has declined or ended? I recommend both. (Approved and done on 28 December 2026.)
19. **Arabic offers (CUS-47).** Should the descriptions of flash sales and combo offers be in Arabic on Arabic pages, and the names in the admin too? In combo 1 the English and the Arabic description seem to be swapped; please check it in the admin. (Approved and done on 28 December 2026; combo 1 is still to be corrected in the admin.)

Q1, Q4, Q6 and Q7 in `docs/PAYMENTS-DELIVERY-SEO-PLAN.md` are also still open.

---

**Phase 1 ends here.** Nothing will be changed until you approve batches or features.

## 9. Fix log

### Batch 1: guest privacy, payment return and gateway addresses (24 December 2026)

| ID | What changed |
|---|---|
| SEC-01 | An order number alone no longer yields a guest key. The key is created when the guest starts the payment and travels with the return address. Keys issued before this fix no longer work: guests get a new link from Track Order. |
| PAY-01 | All four Tabby and Tamara return addresses send the customer to the confirmation page (302), even when the gateway check fails. |
| SEC-11 | The key file and the two logs are no longer tracked, and new ones are ignored. The files stay on disk. |
| New request | The API answers the old shop's exact gateway addresses, so nothing changes in the Geidea, Tabby and Tamara portals. The storefront domain hands them over in both hosting modes. The newer `/api/payments/...` addresses still work. |

**Verified:** 131 backend and 33 frontend tests. On the isolated copy, guest orders were paid through stand-ins for all three gateways using the old addresses, and the customer reached their own confirmation page. A stranger using only the order number got a 404, and a forged Tamara webhook got a 401. The `web.config` rule ran in IIS Express.

**Not verified:** real gateways and the live server. On IIS the hand-over is a 307 redirect, which only works for callers that follow redirects. Each payment also sends Tamara the API's own webhook address, so new Tamara orders do not depend on it. Geidea's callback does, because `Geidea:CallbackUrlOverride` points at the storefront domain; the return page and the background check still confirm those payments.

**For you to do:**

- Check that `Tamara:NotificationToken` on the live API is the real token from the Tamara portal. The old shop accepted any token; the new API refuses a wrong one.
- The old data-protection key is still in git history. Check whether `key-e820cc9c-6dfc-4f63-bf0c-fcf23aa260dc` is in the live `dbo.DataProtectionKeys` table, and remove it if so. That also ends other data protected with it, such as open password reset links. (Checked on 28 December 2026: it is not there.)

### Batch 2: sessions (24 December 2026)

| ID | What changed |
|---|---|
| CUS-01 | An expired session renews on page load. Other requests wait for it, so the cart and orders load as the signed-in customer. |
| CUS-09 | Only a refusal from the server signs the customer out. After a lost connection or a busy server, the site keeps the session and tries again. |
| CUS-24 | Signing out, or a session ending, clears the cart on screen and loads the guest cart. |
| SEC-03 | Logout ends the session on the server, using the renewal key alone. |
| SEC-04 | A password reset ends every session. A password change ends all the others and keeps the current one (new optional field `refreshToken` on `auth/change-password`). |
| SEC-05 | If a replaced renewal key is used again after 30 seconds, that session is ended and logged. The 30 seconds cover a lost reply. Browser tabs now renew one at a time, so they cannot trigger this. |

**Verified:** 139 backend and 44 frontend tests, including parallel renewals on a real database. In the browser, before and after: expired session on a public and a private page, lost connection, three tabs at once, and sign-out.

**Known limit:** ending a session stops renewal, but an access key already handed out works until it expires, at most 60 minutes.

### Batch 3: small urgent fixes (24 December 2026)

| ID | What changed |
|---|---|
| ADM-02 | Search works on orders and products again, and so do the product pickers in the offer forms. A typed amount is compared as a number: "204" finds 204.00 to 204.99, and "204.50" finds exactly that. |
| PRF-01 | The countdown timer only runs in the browser, so server-rendered pages finish during a sale. |
| CUS-11 | The floating call button opens the store's phone number. |
| ADM-04 | An added product appears in the flash sale at once, with its name and quantity. |
| ADM-12 | Combo and flash sale lists show the real item count. Combos also show the normal price and the saving, and "Out of stock" only when that is true, using the shop's own rules. The combo list in the API has three new fields: `originalPrice`, `savingsPercent` and `inStock`. |
| ADM-13 | A product removed from a flash sale or combo stays removed and can be added again. |

**Verified:** 152 backend and 50 frontend tests, and the production build. In the browser, before and after: order and product search, both offer lists, the flash sale form and the call button; after only: the combo list in Arabic, dark, at 375 px. With a sale on, four server-rendered pages gave no answer in 10 seconds before the fix, and answered in 0.8 seconds or less after it.

**Not verified:** the product pickers in the promo code and combo forms were not opened again; they use the same product search. Removing a combo product was checked by a database test only.

### Batch 4: refunds and cancellations (24 December 2026)

| ID | What changed |
|---|---|
| PAY-02 | Every refund is saved in the new table `OrderRefunds` before the payment provider is called. Refunds add up and stop at the order total, only one runs at a time, and the same click sent twice is one refund. If the provider gives no clear answer, the refund shows "Needs checking" and the order waits until staff say whether the money was sent. The order page shows the history and what is left. |
| PAY-03 | An order the customer has paid for cannot be force-cancelled; staff cancel or refund it instead. A forced cancel needs a reason and also tries to cancel the open payment at the provider. |
| PAY-04 | Completing a return either sends its refund or records one made another way (a transaction number is required, except for cash on delivery). Only the return's amount is refunded, so the rest of the order can still be refunded. If the refund fails, the return stays open. |
| PAY-10 | One set of rules in the API (`SVC/OrderRules.cs`) decides which steps an order allows, and the screen shows only those. Refunded, cancelled and unpaid online orders cannot be processed or shipped. A forced completion of an unpaid online order takes its stock and counts its promo code. |
| PAY-16 | A full refund before shipping returns the stock and the promo use. After shipping, staff choose whether the items go back in stock. |
| PAY-18 | Items can be edited only before shipping, on cash orders not yet paid and company orders on account. A new quantity moves the stock difference. Online orders cannot be edited at all, because their amount is fixed at the provider. |

**API:** new `POST admin/orders/{orderId}/refunds/{refundId}/resolve`, open to the same staff as refunds. Order and return details have new fields. `POST admin/returns/{id}/complete` needs `sendRefund: true` or a transaction number for online orders.

**Database:** `backend/sql/2026-12-order-refunds.sql` creates the table and imports past refunds from the order history. **Correction (batch 5):** the live site does not run it at start, because `appsettings.Production.json` turns startup scripts off (`Database:InitializeOnStartup: false`). Run it by hand on the live database before publishing.

**Verified:** 194 backend and 57 frontend tests, and the production build. Before and after, against stand-in payment providers: three refunds of 300 on a 383 order (now only the first is accepted), forced cancel, return refund, shipping a refunded order, and editing a paid order. Six full refunds at once sent one refund. In the browser: refund, record, needs checking, return and cash order edit, plus Arabic at 375 px and dark mode.

**Not verified:** nothing was sent to the real Geidea, Tabby or Tamara. The import ran on test data only.

**For you to do:** publish the API and the storefront together. Run the script above on the live database first; admin order pages do not open without it. Cash on delivery orders become "Paid" on delivery since batch 6 (PAY-17).

### Batch 5: stock (24 December 2026)

| ID | What changed |
|---|---|
| STK-01 | Every order takes its stock when it is placed, not when it is paid, and is refused if there is not enough. An unpaid online order gives the stock back when the payment fails, is cancelled or passes the time limit (20 minutes, checked every 5). A customer who tries again takes over the stock of their own unpaid order. If a payment still arrives after the stock went to someone else, the order is accepted, the missing units show on it as "Out of stock when paid", and staff get an email and a notification. |
| STK-02 | Stock counts are locked in one fixed order and changed by plain additions and subtractions, so simultaneous orders, payments, cancellations and returns no longer overwrite each other. Each order records whether its goods are out of the count, so they are taken once and given back once. |
| STK-03 | For products with variants, only the variant's own count decides. The product's count is the total of its variants and follows every change. |
| STK-04 | Saving a product or variant leaves stock alone unless the count was edited. If stock moved while the page was open, nothing is saved, the page shows the current count and keeps the other edits. |

**API:** `stockQuantity` is optional when updating a product or variant, and needs `expectedStockQuantity` (the count the page showed). The answer is 409 when stock has changed. Order lines have a new `stockShort`.

**Database:** `backend/sql/2026-12-stock-reservation.sql` adds `orderHeaders.StockTaken` and `orderDetails.StockShort`, and once sets each variant product's count to the total of its variants. It can be run twice safely. When startup scripts are off, the API now logs a fatal message naming any script that is missing.

**Verified:** 213 backend and 60 frontend tests, and the production build. Before and after, on the test copy with stand-in payment providers: three customers ordering one unit (all three paid before; now one order is accepted), eight payments at once (stock fell by 2 before, by 8 now), a variant whose product count is 0, and saving a product after a sale. 24 checkouts at once for 20 units sold exactly 20. That check first exposed database deadlocks between simultaneous checkouts, which were fixed and have their own test. In the browser: product and variant saves with a stock conflict, the order badge, and the cart after coming back from payment, plus Arabic at 375 px and dark mode.

**Not verified:** nothing was sent to the real Geidea, Tabby or Tamara. The script ran on test data only. Stock coming back after the time limit is covered by database tests, not by waiting for the live timer.

**For you to do, in this order:** run `backend/sql/2026-12-order-refunds.sql` and `backend/sql/2026-12-stock-reservation.sql` on the live database, then publish the API and the storefront together. Orders fail if the API is published first. Keep `PaymentVerification:Enabled` on; without it, unpaid orders hold their stock.

**Left as it is:** a product can show "out of stock" for up to about 25 minutes while someone is paying. A combo that contains a variant product without a chosen variant uses the product's total and does not lower a variant's count (3 such rows in the test data); choose a variant in those combos.

### Batch 6: payment checks (24 December 2026)

| ID | What changed |
|---|---|
| PAY-05 | An unpaid order is cancelled only when the payment provider clearly says "not paid" or does not know the payment. With no answer, an unreadable answer, a wrong amount or a missing amount, the order and its stock are kept and the shop asks again every 5 minutes. After about 30 minutes staff get one email and one notification listing all such payments, then a reminder once a day. The order and service purchase pages explain what to do. |
| PAY-06 | Service payments use their own number range (900000000 plus the purchase number) at Geidea, Tabby and Tamara. Order numbers are unchanged. Geidea's own payment id is saved, and one payment cannot be used twice. A Geidea payment without an amount is no longer accepted. |
| PAY-17 | Marking a cash on delivery order as delivered records the cash as collected, so the order becomes "Paid" and can be refunded. The confirmation says so and shows the amount. "Delivered, cash not collected" keeps it pending, and "Cash collected" records it later. |
| SUS-03 | Card refunds use the address, payment id and signature in Geidea's documentation. For older orders the id is looked up first, and nothing is sent if Geidea does not confirm the payment. Cancelling asks Geidea first and stops if the customer has already paid. |

**API:** `POST admin/orders/{id}/deliver` accepts an optional `cashCollected` (default true). New: `POST admin/orders/{id}/collect-cash`, for the same staff as delivery. Order details have a new `paymentUnconfirmedSince`; service purchase details have that and `gatewayReference`.

**Database:** `backend/sql/2026-12-payment-references.sql` adds `GatewayOrderId` and `PaymentCheckAlertAt` to `orderHeaders`, and those two plus `GatewayReference` to `ServicePurchases`. It can be run twice safely and changes no existing data.

**Verified:** 276 backend and 64 frontend tests, and the production build. Before and after, on the test copy with a stand-in for Geidea and the live timer: an order whose payment could not be checked for 45 minutes (cancelled before; now kept, staff emailed, and paid by itself when Geidea came back), a card refund (refused before, accepted now), delivering and refunding a cash order, and an order and a service purchase with the same number (one payment paid for both before). In the browser: the delivery, cash and payment messages in English, Arabic at 375 px and dark mode.

**Not verified:** nothing was sent to the real Geidea, Tabby or Tamara. The refund signature follows Geidea's written recipe, but that recipe does not reproduce the sample signature on the same documentation, so only a real or sandbox refund can prove it. The outage was tried with Geidea only; Tabby and Tamara are covered by rule tests. The script ran on test data only.

**For you to do, in this order:** run `2026-12-order-refunds.sql`, `2026-12-stock-reservation.sql` and `2026-12-payment-references.sql` (all in `backend/sql`) on the live database, then publish the API and the storefront together. Then make one small card refund and one service card payment, and check both in the Geidea portal.

**Left as it is:** cash orders delivered before this batch stay "Pending" until staff press "Cash collected". Company orders on account are not marked paid on delivery. Collected cash now counts in the dashboard revenue, which counts paid orders (question 6). If an old service purchase and an order share both number and amount, staff are asked instead of the system guessing. Tamara payments without an amount are still accepted, because they are tied to an id the shop saved itself.

### Batch 7: offers and promo codes (24 December 2026)

| ID | What changed |
|---|---|
| CUS-02 | The cart finds the running flash price itself, however the product was added. The product page, search, related products and "bought together" show the same price, with the normal price struck through and the units left. |
| CUS-03 | The best running offer on a service is applied on the server. The summary shows the subtotal, the discount and what is due now. |
| CUS-10 | A combo with no product marked "required" needs all its products. The shop, the cart and the stock use the same rule, and the combo form explains it. |
| PAY-07 | The discount is worked out from the same lines the customer pays for. An ended combo adds nothing, and the discount is never more than the amount. |
| PAY-08 | Limits count every order. Guests are counted by email, and a guest and an account with the same email count as one person. |
| PAY-09 | Orders and services share one promo check, with the same limits. "Exclude all services" and excluded services are respected. Uses on services are recorded and listed for staff. |
| PAY-19 | A use is held when the order is placed, and given back when the order is cancelled, refunded or expires. A customer who tries again takes over the use from their own unpaid order. |
| PAY-20 | Prices are read again on every cart load. If a sale has ended, the cart, the drawer and the checkout say what the price was and what it is now. An order is refused if its total differs from the one on the screen, and the new total is shown. |
| ADM-05 | Offers and codes run until the end of their last day, UAE time. A campaign can last one day. |

**API:** cart lines have an optional `previousUnitPrice`; flash product prices have `availableQuantity`. Placing an order accepts an optional `expectedTotal`, and buying a service an optional `expectedAmount`. In the list of uses of a code, `userId` and `orderId` can now be empty, and `servicePurchaseId` is new.

**Database:** `backend/sql/2026-12-promo-usage.sql` lets `PromoCodeUsages` hold guests (email) and service purchases, and adds `PromoCodeId` and `PromoCodeText` to `ServicePurchases`. It also changes data: promo codes, flash sales, combos and service offers that end today or later at 00:00 now end at 23:59:59 of that day. Ended ones are not touched. It can be run twice safely.

**Verified:** 302 backend and 72 frontend tests, and the production build. Before and after on the test copy, through the API: each finding above failed before and works now, including five guests using a one-use code at the same moment (five orders got it before, one now). In the browser: the product page, cart, checkout, service checkout and offer forms in English, with Arabic at 375 px and dark mode for the main ones. When a sale ended during checkout, the old page refused the order for ever at the old total; the new one shows the new total, and the second try goes through.

**Not verified:** the script ran on test data only. Payments used a stand-in for Geidea.

**For you to do, in this order:** run `2026-12-order-refunds.sql`, `2026-12-stock-reservation.sql`, `2026-12-payment-references.sql` and `2026-12-promo-usage.sql` (all in `backend/sql`) on the live database, then publish the API and the storefront together. Then open your running codes and untick "Exclude all services" on each one that should work on services: it is ticked by default and was ignored until now.

**Good to know:** limits count from publishing on; older guest orders are not added. During a flash sale a customer cannot add more than the units left at that price; a larger line that was already in the cart keeps the normal price. If a customer pays two orders that used the same last use, both are accepted, and the order history says "Promo Limit Passed" (for a service, only the log). "Maximum discount" now also limits fixed-amount codes on products. Staff see no discount amount for a service that also had an offer, because the two are saved as one number.

**Left as it is:** the promo code that can be linked to a service offer is still not a condition: the offer applies to everyone, as the page shows.

### Batch 8: what staff see in orders (24 December 2026)

| ID | What changed |
|---|---|
| ADM-01 | Order lines show the variant bought, or the combo's name with everything in it. The same names are used on the admin order and return pages, the customer's order, return and return request pages, the invoice, the confirmation email, and the staff emails about returns and short stock. |
| ADM-03 | Moving to another record opens a fresh page for it, on every admin page and on the customer's order, return, combo and flash sale pages. Staff are still asked first when there are unsaved changes. The blog editor no longer reports changes when nothing was edited. |
| ADM-06 | "Revenue today" has its own card and counts money received today for orders, minus refunds made today. It counts on the day the money moves, so a cash order counts when the cash is collected. |
| ADM-07 | "Ready to process" counts paid, company account and cash orders nobody has started on. It drives the menu badge, the first dashboard tile and a new tab in the orders list. A test compares it with the "Start processing" button for every combination of statuses. |
| ADM-11 | A tab now lists exactly the orders it counts. "Processing" includes orders being prepared, "Shipped" includes out for delivery, and a new tab holds returned and refunded orders, so every order is under one status tab. The payment filter offers the real statuses. |

**API:** order and return lines have `variantName`, `variantNameAr`, `comboName`, `comboNameAr` and `contents`. The dashboard has `ordersReadyToProcess` and `ordersReturned`; order statistics have `readyToProcess` and `returned`. The orders list accepts `status=ReadyToProcess`, and the main statuses match their whole tab. `revenueToday` keeps its name with the new meaning.

**Database:** no change.

**Revenue rule (question 6):** orders with payment Paid, Partially refunded or Refunded, on their payment date, minus finished refunds on their own date. Delivery and VAT are included. Company orders count once paid. Service purchases are not included, as before. An order that staff force-complete now gets a payment date, so it counts too.

**Verified:** 308 backend and 79 frontend tests, and the production build. Before and after on the test copy: revenue showed AED 45,167.40 (every order placed that day) and now shows AED 6,049.70, the same as a direct count in the database; delivering a cash order of 444 added 444, and a refund of 11 took off 11. The "Approved" tab counted 69 and listed 64; every tab now matches. Six kinds of admin page kept the first record before and show the right one now. The screens were opened in English, Arabic at 375 px and dark mode, and the invoice and email were read.

**Not verified:** the staff emails about returns and short stock were not opened, only built from the same names. Employee and Admin sign-ins were tried, but not on live data.

**Left as it is:** the contents of a combo are read from the combo as it is set up now, and the staff page says so. Saving a copy with each order needs a database change. The product profit export still counts a combo under its first product. Tamara still receives the product title only.

**Good to know:** some variants have Arabic text in their English fields, so it also shows in English orders and invoices. Correct it in the product's options.

### Blog editor: lists no longer lost (24 December 2026)

| ID | What changed |
|---|---|
| ADM-34 | Opening a post keeps its bullet and numbered lists, and so does saving it. Bullets are saved as bullets: the editor used to store them as a numbered list, so the shop showed numbers. Lists saved that way before are read correctly and put right on the next save. Links inside the shop still open in the same tab. Markers in the Arabic editor no longer sit on top of the text. |

**API and database:** no change.

**Verified:** 82 frontend and 308 backend tests, and the production build. All 16 posts in the test copy were edited and saved in both languages: all 32 texts kept everything else, apart from invisible line breaks between tags and `&` now written as `&amp;`. The editor was opened in English, dark mode and Arabic at 375 px, and one saved post was read in the shop in Arabic.

**Not verified:** the posts on the live site. Text that was already lost there cannot be brought back by this fix; it has to come from a database backup or be written again.

**Left as it is:** the editor's toolbar icons are hard to see in dark mode (batch 12).

### Batch 9: checkout (24 December 2026)

| ID | What changed |
|---|---|
| CUS-04 | Company accounts can order. They see one payment method, "Pay on invoice". The page now offers only what the server allows; if the methods cannot be loaded it says so, with "Try again", and no longer falls back to card. |
| CUS-05 | Enter goes to the next step and never places an order from an earlier one. Repeated clicks send one order. Each order carries a one-time key, so the same order sent twice is placed once. If no answer arrives, the page says it is safe to press "Place order" again. |
| CUS-06 | The confirmation page tells confirmed, waiting for payment, payment failed, cancelled and returned orders apart. A waiting order is checked again after 4 seconds and has a "Check payment again" button. |
| CUS-13 | Without a delivery charge the page says "Choose a city", "Calculating" or "Not calculated", and shows "Total before delivery". The order is blocked until there is a charge, and there is a "Try again" button. Only the city and area chosen last count. |
| CUS-14 | What was typed stays after a refresh, in that browser tab only, until the order is confirmed or the customer signs out. The step is in the address, so Back goes to the step before. |
| CUS-15 | A guest whose order went to an account sees its number, whether it is paid, and a sign-in link that opens the order. The secure link rule is unchanged: orders of an account still open only after signing in. |

**API:** `POST /api/checkout` accepts an optional `checkoutKey` (16 to 64 letters, digits or dashes). Without it, everything works as before. The same key with other details is refused. A cancelled order, or one whose payment could not start, gives its key back.

**Database:** one new column, `orderHeaders.CheckoutKey`, with a unique index. Run `backend/sql/2026-12-checkout-key.sql` on the live database before publishing. With the earlier batches, the scripts to run are, in order: `2026-12-order-refunds.sql`, `2026-12-stock-reservation.sql`, `2026-12-payment-references.sql`, `2026-12-promo-usage.sql`, `2026-12-checkout-key.sql`.

**Found while checking, and fixed:** a paid guest order could leave its items in the cart, when the payment company's message arrived before the customer came back, or when the order went to an account. The confirmation page now empties the cart if it still holds exactly what was ordered.

**Verified:** 315 backend and 100 frontend tests, and the production build. Before and after on the test copy: four Enter presses in the street field made four orders, now none; an order whose answer was lost was placed twice when sent again, now once; a company order was refused, now placed; failed delivery showed AED 0.00, now "Not calculated"; a refresh on the review step kept everything, and Back was tried from every step. In a database test, six identical orders sent at the same moment make one. Unpaid, failed and cancelled orders were opened, and the changed screens were seen in Arabic at 375 px and in dark mode.

**Not verified:** real Geidea, Tabby and Tamara pages. The payment window and the gateways were stand-ins.

**Left as it is:** the white cards on the confirmation page in dark mode (batch 12). Paying for an existing unpaid order is not possible; the customer orders again (feature proposal 1). When a linked guest order is paid, the cart saved in that account is emptied too, as before.

### Batch 10: returns (24 December 2026)

| ID | What changed |
|---|---|
| PAY-11 | The quantities of one order line are added up, so nobody can return more than was bought. One line can still be split, for example one unit opened and one not. |
| PAY-12 | A return gives back what was paid: the price less the promo discount on those items. Each order line now records its part of the discount at checkout, so products the code left out are returned at full price. Older orders share the discount over all lines. The customer's request page, the return pages and the staff refund form show the discount. Returns that are still open get the right amount too. |
| PAY-13 | When a return is rejected or cancelled, the order goes back to the status it had, and the customer can ask again within the window. Every return step is now in the order history. |
| PAY-14 | The 14 days start when staff mark the order delivered. Orders not yet marked delivered keep 30 days from shipping. Two requests sent together open one return, and two staff members cannot take different steps on it at the same moment. |
| PAY-15 | A completed return and its stock change happen together. If the stock cannot be changed, the error is logged, the return stays open and staff can complete it again; the money is not sent twice. A return whose refund was made can no longer be cancelled. |

**Refund on "Complete":** unchanged from batch 4. Staff choose to send the refund or to record one made elsewhere; nothing is sent automatically.

**API:** new response fields only: `promoDiscount` on order lines and returns, and `refundedAmount` on the staff return page.

**Database:** one new column, `orderHeaders.DeliveredDate`. Run `backend/sql/2026-12-return-window.sql` on the live database before publishing, after the five earlier scripts. It fills in the delivery date from the order history; without one, the shipping date counts as before. Once, it also gives orders left at "ReturnRequested" by a rejected return their last status back ("Delivered" if the history does not say). The discount per line uses `orderDetails.PromoCodeDiscountAmount`, which was already there and unused.

**Also fixed:** the notes field on a return request allowed 2,000 characters, more than the 1,000 the database keeps, so long notes could not be sent. It now stops at 1,000 (found by reading the code).

**Verified:** 333 backend and 103 frontend tests, and the production build. Before and after on the test copy: "bought 2, return 2 + 2" was accepted for AED 716, now refused; one unit of 179 with 10% off gave back 179, now 161.10; a rejected return left the order stuck, now "Delivered" and open for a new request; six requests together opened three returns, now one. The script was run on the test copy and freed its three stuck orders. A failed stock change, late delivery and six staff steps at once were checked in database tests. The request page (English, Arabic at 375 px), the customer's return page (Arabic, dark, 375 px) and the staff return page (English, and Arabic in dark mode) were opened.

**Not verified:** a refund through the real gateways, and the script on live data. The staff message for "refund done, stock failed" was tested by code, not seen on screen.

### Batch 11: security hardening (24 December 2026)

| ID | What changed |
|---|---|
| SEC-02 | Only administrators can refund, settle an unclear refund, complete a return, force-cancel, force-complete, change a price and export orders or returns. Employees can now see, approve and hide reviews, which their menu already offered but the API refused; only administrators delete them. The screens show employees only what they may do, and say who does the rest. A test lists every address an employee may use, so a new one has to be opened on purpose. |
| SEC-06 | The customer's address is taken only from servers we trust: this computer, private networks and those named in `TrustedProxies`. Calls that a shopper's browser makes through the Node server are counted per shopper. (The calls that server makes itself while it builds pages were not; batch 15 corrects that.) |
| SEC-07 | Only sentences written for customers reach them. Anything else becomes a general sentence with a reference number; the details are in the log under that number. |
| SEC-08, SEC-20 | Uploads are checked by content, not by name, and replace the old file only once accepted. Only the shop's own pictures can be deleted. |
| SEC-09 | One safe cell for every export, in the API and in the tables. Phone numbers and plain numbers stay as they are. |
| SEC-10 | The shop and the API send a content security policy: a page runs only the scripts it names. `scripts/apply-csp.mjs` runs after every build and stops it if a page would be blocked. |
| SEC-12 | Checkout tells whether an email has an account only after a code confirmed it. Before that it offers a neutral "Save this order to my account", which needs the code. Sign-in gives one answer for an unknown email, a wrong password and a paused account. |
| SEC-13 | The API documentation is off outside development. |
| SEC-14 | Rights in a staff sign-in last 10 minutes instead of 60. The session renews itself, so staff notice nothing. |
| SEC-15 | Own limits for promo codes, session renewal, orders and returns, with a clear sentence when one is reached. |
| SEC-16 | Unsubscribing an address you are not signed in with sends it a link (valid 7 days). Nobody can ask who is subscribed. |
| SEC-17 | A Google sign-in can be finished only in the browser that started it. |
| SEC-18 | The payment state of a service purchase needs the owner's sign-in or a key given to the browser that paid. Product orders had the same gap and got the same check. |
| SEC-19, SEC-21, SEC-22 | Only administrators join the admin notification group. Emails are shortened in logs. A review never shows an email as the name. |

**API:** `paymentKey` in the answers of both checkouts, and `paymentKey` / `accessToken` in both `complete-payment` requests (403 without proof). `newsletter/status` needs a sign-in; `newsletter/unsubscribe` takes a `token` and answers `confirmationSent`; `isReactivated` is gone. Google sign-in needs `challenge` and `verifier`. **Publish the API and the storefront together.** Payment gateway addresses are unchanged.

**Database:** none.

**Settings (all optional):** `TrustedProxies`, `Swagger:Enabled`, `Jwt:StaffAccessTokenMinutes`, `Smtp:LogBodies`. If a CDN such as Cloudflare stands in front of the API, name its ranges in `TrustedProxies`, or all its visitors share the limits.

**Verified:** 391 backend and 117 frontend tests, and the production build. Before and after on the test copy: an employee set a price of 179 to 1, exported all orders, and a stranger unsubscribed a customer and read an order's payment state; all are refused now. A made-up picture (HTML named .png) was accepted, now refused. With the policy on, 26 public and 12 staff pages of the static site and 26 pages of the Node server loaded without a blocked script. Saving an order to an account, a free service purchase and unsubscribing were done from start to end. The changed screens were compared in English, and the checkout, service, unsubscribe, sign-in and order pages also in Arabic, dark, at 375 px.

**Not verified:** a real Google sign-in, and real Geidea, Tabby and Tamara payments under the new policy: the test browser cannot reach them. If the browser blocks Geidea's payment window, checkout falls back to Geidea's own page. The policy on the live server, and its proxies.

**Left as it is:**
- Checkout still shows that an email has ordered before, because such customers need no code (their orders stay private).
- A code confirms an email for everyone for a short time, not only for the browser that entered it.
- The session keys stay in browser storage. Moving them to cookies needs the shop and the API on one site.
- Google Tag Manager is off today. Before turning it on, add it to the policy (see `analytics.service.ts`).
- Pages rendered by the Node server cannot be checked at build time beyond the events in our own templates.

### Batch 12: dark mode and contrast (25 December 2026)

| ID | What changed |
|---|---|
| CUS-07 | The fixed white boxes now use the theme's card colour: confirmation, track order, account, orders, returns, subscriptions, wishlist, forgot and reset password, blog, flash sales, combos, service pages, the step bar and the bottom bar. White stays only behind product photos. |
| CUS-30 | The light grey, green and pink used for text are darker (lighter in dark mode), so they reach 4.5:1: hints, step labels, "Only 2 left", the brand tag, the footer and the newsletter form. |
| CUS-39 | The side panel heading on forgot and reset password is white. |
| ADM-27 | Menu headings, hints, "Danger zone" and the order steps can be read in both themes. |

**How it works now:** colours that carry white text have their own fixed tokens (`berry-solid`, `sky-solid`, `violet-solid`, `citrus-solid`, `danger-solid`, next to the existing `brand-solid`). Their namesakes turn pale in dark mode, which is why white text on them vanished.

**Visible in light mode too:** the orange banners are a deeper orange, because white on the old yellow end was 2.2:1. Green-to-blue buttons end in a darker blue.

**Also fixed:**
- Two headings on the home page ("Hot deals" and the newsletter) were black on a coloured band in light mode.
- The blog editor's toolbar, menus and links follow the theme (left over from the blog editor fix).
- The glow of the "Find your supplement" button turned as a long coloured bar over the page and the bottom bar. It now stays around the button.
- Plain text buttons, such as "Download invoice", showed the browser's default frame. It is gone.

**API, database, settings, texts:** none.

**Verified:** 127 frontend and 391 backend tests, and the production build. New tests measure every text colour against its backgrounds in both themes, so a shade that is too pale fails. A script then read the real colours of about 22,400 texts and icons per theme on 85 pages and states, customer pages at 375 and 1366 px, before and after: texts below the target fell from 4,645 to 32, and white or light boxes with unreadable content are gone. Of the 32, 28 are on the Offers banner, where the script only estimates the gradient; a check of the actual pixels passes. The other 4 are the dots between date and author. The main screens were compared by eye in English, and in Arabic at 375 px in both themes.

**Not verified:** a real phone or screen reader, and admin pages in dark mode on a phone except the order page.

**Left as it is:**
- Rating stars stay yellow (2.15:1 on white); the rating stands next to them as a number, or in the label for screen readers. Small arrows between links are decoration and stay light.
- The dashboard chart colours ignore dark mode (ADM-30, batch 14).

### Batch 13: customer mobile and states (25 December 2026)

| ID | What changed |
|---|---|
| CUS-08 | Every option can be chosen. If the combination is not made, the other options move to the closest one that is, in stock first. Sold-out values are crossed out but can be chosen, to ask for a stock alert. Variants that leave an option out (a flavour without a size) can now be bought; choosing a value again takes it out. |
| CUS-12 | On phones and tablets the floating contact buttons are gone from cart, checkout, sign-in, account, order and return pages. Elsewhere there is one smaller button: WhatsApp, or the phone when WhatsApp is off. Desktop is unchanged. |
| CUS-16, 17 | A page that could not load says so and has "Try again". "Not found" shows only when the shop answers that. The offers page shows the parts that did load. Several failures at once make one message. |
| CUS-18 | Leaving a product, or changing a filter, cancels the earlier request. |
| CUS-19 | A failed add says why. The heart, signed out, opens the sign-in page and leads back. |
| CUS-20, 21 | The cart marks lines that are sold out or ask for too many, and checkout is blocked until they are changed. "Clear cart" can be undone, promo code included. The drawer has loading and error states, combos open the combo, and the amount is called "Total". |
| CUS-22 | Was already fixed in batch 7. A test now covers it. |
| CUS-23, 32 | Order again adds the combo itself. Order again and "bought together" name what could not be added, and trying again does not add twice. |
| CUS-25 to 27 | Track order starts empty and says "sent" only when it was. Sign-in, sign-up and Google lead back to the page the customer came from. The buttons are always on and the fields say what is wrong. A changed email must be checked again. |
| CUS-28 | Dates follow the language on all customer pages. Arabic product names show in wishlist, orders, returns, flash sales and combos. |
| CUS-29, 38 | Dialogs take the keyboard focus and give it back. Tab arrows follow the reading direction. The return condition is translated. |
| CUS-31, 33, 34 | The shop toolbar wraps. Drawer, dialog, footer and cart quantity buttons are at least 44 px on phones. One sort control is left on desktop. |
| CUS-35 | Price sorting uses the price on the card. |
| CUS-37 | The finder has an error state and flash prices. |
| CUS-40 to 42 | One active item in the bottom bar; no bullets in the account menu. The store photos are in this site. A failed invoice says so; Cancel on a guest return keeps the access. |
| CUS-43 | A stock alert looks at the chosen option, and someone who was told once can ask again. |
| CUS-44 | New notifications link customers to their own pages; older ones are corrected when opened. |
| CUS-45 | Deleting an option leaves the cart line, marked as out of stock. It is no longer swapped for the cheapest option. |

**API:** extra optional fields only: `titleAr` on order lines, combo contents, combo items, flash sale items and wishlist items; `productTitleAr` on return items; `comboOfferId` on order lines. Publish the API and the storefront together. **Database, settings, permissions:** none.

**Verified:** 161 frontend and 399 backend tests, and the production build. 23 pages and states were compared before and after, mostly in Arabic at 375 px, plus 320 px, desktop, English and dark mode, against the local test database; server errors and sold-out cart lines were simulated. No sideways scrolling was measured. Tried in the browser: options on three products, undo of "Clear cart", the heart when signed out, sign-up with empty fields, and keyboard focus in quick view.

**Not verified:** a real phone or screen reader, a real Google sign-in, and a real stock-alert email.

**Left as it is:**
- CUS-36: quick view on phones is your choice.
- Other small controls are 32 to 42 px on phones: product card hearts, "view all" links, form fields and category pills.
- Combo and flash sale descriptions in Arabic are not in the API. Dates in the admin are for batch 14.

### Batch 14: admin forms and lists (25 December 2026)

| ID | What changed |
|---|---|
| ADM-08 | "Save changes" saves edited variant rows together with the product, or nothing at all. Unsaved rows count as unsaved changes. An empty price or stock names the variant. If units were sold meanwhile, nothing is saved and the real count shows. |
| ADM-09 | Users have pages, search, sorting and separate counts for staff and customers. |
| ADM-10 | Employees can open and approve reviews. This came with batch 11 and was tried again here. |
| ADM-14 | Adding a product to a flash sale or combo asks which variant. "All variants" (combos: "No specific variant") is still possible. The item list names the variant. |
| ADM-15, 16 | Sorting and paging cover the whole list, not one page: orders, products, users, reviews, newsletter, service purchases. A late answer never replaces a newer one. A row that leaves the page leaves the selection. |
| ADM-17 | "Generate" and "Convert" keep typed text, so there is nothing to ask about. "Convert" first explains that stock then starts at 0. The badge and total count the variants. |
| ADM-18 | The "Notify subscribers" tick is gone. A saved offer that is live and has products has a "Send announcement" button. It asks first, sends in the background, shows sent and failed counts, and every email has an unsubscribe link. |
| ADM-19 | A failed load shows one message with "Try again" on lists, dashboard, detail and edit pages. "Not found" shows only when the server says so. |
| ADM-20 | Messages give the server's reason. Deleted categories, brands, flash sales and combos can be restored; offers come back switched off. |
| ADM-21 | Side panels ask before they close with typed text. Escape closes only the panel in front. |
| ADM-22, 23 | Blog has Visible and Hidden tabs. Services say whether they were switched on or off. Service offers show live, scheduled, ended or off. |
| ADM-24, 25 | Payment and service status are lists, checked by the server; a changed payment status is confirmed. A new user starts as Employee (Customer on that tab) and a role change is confirmed. |
| ADM-26 | Deleting the banner video or poster asks first. Failed loads say so instead of "none". |
| ADM-28 | Employees see product names without a link they may not open. |
| ADM-29 | Roles, statuses, order history names and the remaining server messages are in Arabic. Admin dates follow the language. |
| ADM-30 | Dashboard labels and links open the matching list. Charts can be read in dark mode. |
| ADM-31, 32 | The city areas path no longer links to a missing page. Going back keeps filters, sorting and page. The user menu and tabs work with the keyboard. |
| ADM-33 | Offer status comes from the server, in UAE time. |

**API:** `GET admin/users` now returns pages instead of a plain list. Added: sorting, restore, announcement, `state` on offers and variant names on offer items. Product save accepts more variant fields. `notifySubscribers` is ignored. An unknown payment or service status is refused. Publish the API and the storefront together. **Database, settings:** none.

**Verified:** 188 frontend and 419 backend tests, and the production build. 47 admin pages and states were compared before and after, mostly on desktop, plus Arabic, dark mode and 375 px, against the local test database. No sideways scrolling was measured. Tried in the browser: saving variant price and stock, adding one variant to a flash sale, an announcement to three test addresses, deleting and restoring a flash sale, sorting and going back, the keyboard menu, the confirmations, and reviews and stock alerts as an Employee.

**Not verified:** a real email to subscribers, a list with hundreds of subscribers, and a screen reader.

**Left as it is:**
- An announcement that a restart interrupts shows "stopped" and does not continue by itself. Failures are counted and logged, not kept per address.
- The details line in the order history stays in the language the server wrote it in.
- The returns list still loads all rows at once.

### Batch 15: speed and search (25 December 2026)

| ID | What changed |
|---|---|
| PRF-02 | The API makes smaller WebP copies of shop pictures when the shop asks for them, and keeps them. Every screen asks for the width it shows; zoom, sharing and search engines still get the original. 38 test pictures went from 6.1 MB to 0.8 MB. The home video waits until the page is loaded and its banner shows. With data saver or a slow connection it is not loaded at all. |
| PRF-03 | Pages keep room for what is still loading. The footer starts below the first screen, icons keep their size before their font arrives, and the product breadcrumb stays on one line. |
| PRF-04 | The first download went from 1.04 MB to 815 kB (195 kB compressed), its styles from 201 to 128 kB. An unused component theme is gone. The editor styles, the phone menu, the contact buttons, the bell and the Arabic server messages load when they are needed. The build now warns at 900 kB and stops at 1.1 MB. |
| PRF-05 | After any save in the admin, the shop shows the change at once. |
| PRF-06 | The statistics are counted in the database. The list got its pages in batch 14. |
| PRF-07 | Only requests for something that is in stock are read, 200 at a time. Each email is noted right after it is sent, so a restart cannot send it twice. |
| PRF-08 | Product and order exports read only the columns of the file, row by row. "Generate" refuses more than 200 variants with a clear sentence, and creates all of them or none. "Regenerate" for product links first explains that old links stop working. |
| SEO-01 | On Node hosting, a missing product, post, offer, service or page answers 404. |
| SEO-02 | On Node hosting, a returning English visitor goes to the English address (`?culture=en`) before anything shows. Static hosting never had this problem. |
| SEO-03 | A missing product and an order that is not yours have a main heading. So have pages that could not load. |

**Found while testing, fixed too:** on Node hosting, the shop's server builds the pages of all visitors from one address. About 25 page views a minute used up the request limit of that address. After that, pages went out saying "We could not load this", with the status "OK" for search engines. In a test with 90 page views in a minute, 47 were like that. Now answers that the API still has in memory do not count towards the limit, and 180 of 180 pages were fine. A page that really cannot load answers 503, so search engines come back later.

**Measured** on a slow connection (150 ms, 1,250 KB/s), Arabic, static hosting. "Jump" adds up every movement while loading and scrolling; the target is 0.1. The test servers do not compress files, so a server that does sends less, before and after.

| Screen | Desktop, first view | Jump | Phone, first view | Jump |
|---|---|---|---|---|
| Home | 5,366 to 2,352 KB | 0.813 to 0.001 | 5,780 to 2,285 KB | 0.731 to 0.002 |
| Shop | 4,797 to 1,697 KB | 0.720 to 0.002 | 3,663 to 1,626 KB | 0.793 to 0 |
| Product | 3,966 to 1,806 KB | 0.581 to 0 | 2,828 to 1,764 KB | 0.768 to 0 |
| Cart | 2,820 to 1,633 KB | 0.329 to 0.002 | - | - |
| Checkout | 2,844 to 1,651 KB | 0.434 to 0 | - | - |
| Account | 2,647 to 1,607 KB | 0.739 to 0.035 | - | - |
| Sign in | 2,665 to 1,614 KB | 0.476 to 0 | - | 0.732 to 0 |

On Node hosting the main part of the home page shows after 0.4 s instead of 2.0 s on desktop, and the shop after 0.6 s instead of 1.6 s (test computer).

**API:** picture addresses take an optional `?w=` (160, 320, 480, 640, 960 or 1280). Without it nothing changes. **Database, settings:** none. **Folder:** copies are kept in `App_Data/pictures`, next to the season file; it can be emptied at any time. Publish the API first or together with the storefront: an older API ignores `?w=` and browsers would keep the large picture.

**Verified:** 447 backend tests (192 on a real test database), 202 frontend tests, the production build and its security policy check. 33 screens and states were compared before and after, and Home and Product at seven widths from 320 to 1920 px on both kinds of hosting. Tried in the browser: the video, the phone menu, the bell, the contact buttons, the cart drawer, quick view, zoom, switching the language, the season ribbon, the editor and the link warning. On the test API, changes to a brand, a category, a price and the season showed in the shop at once.

**Not verified:** the live server and its real speed, real phones and Safari, how search engines react, the season ribbon on Node hosting, and the time an export of many thousands of rows takes.

**One mistake:** a test build used the live address, and its server tried 66 read requests to the live API. None got through and nothing was written. The test build script now refuses that address.

**Left as it is:**
- The first download is still above 500 kB. What remains is mostly Angular itself and the site's texts (144 kB); splitting the texts by screen is a larger change. The styles of cart, checkout, product and shop are still 13 to 19 kB each.
- Static hosting (SmarterASP) cannot send 404: a missing page says so and is marked "do not index", but answers 200.
- See-through, rotated and animated pictures are sent in full size.
- Old product links are not redirected after "Regenerate"; the warning says so.
- When Google Tag Manager is switched on: English visitors who land on an Arabic address are sent on once, so the source of that visit can be lost.

### Batch 16: reports, clean-up and what came up on the way (28 December 2026)

| ID | What changed |
|---|---|
| PAY-27 | **Critical, and older than this review.** A quantity cannot turn negative any more, so an order can no longer be had for the price of its delivery. |
| ADM-35 | New brands and combo offers can be saved, and products can be added to a combo offer. New products get the right date. Texts that are too long for the database get a clear answer instead of an error. |
| PAY-21 | A service discount is taken off once, in the totals, the VAT and the export. A purchase counts as paid only when its payment is confirmed. After a deposit, customers see what is paid and what is due at the appointment. |
| PAY-22 | The order export takes the VAT after the discount, like the invoice, and has two new columns at the end: promo discount and delivery. The profit file takes off discounts and refunds, shares a combo over its products, and lists products without a cost. The invoice no longer says "Delivery: Free" when delivery was charged. |
| PAY-23 | All amounts are calculated exactly, to two decimals. One script stores them that way too; it is run later, by hand (see below). |
| PAY-24 | Staff hear about an online order when it is paid, not before. Cash and company orders are announced at once. A link that is sent again names the real state of the order, without "confirmed" for a cancelled one. |
| PAY-25 | Forms and lists of flash sales, combo offers and service offers warn when an offer costs as much as buying normally, or more. It can still be saved. |
| PAY-26 | An offer linked to a promo code applies only when that code is entered. It then replaces the code's own discount and exclusions. The code's limits, dates and minimum still count. |
| PAY-28 | After a declined service payment the promo code can be used again. A service that was cancelled because its payment was late is active again when the payment arrives. If staff cancelled it, it stays cancelled. |
| PAY-29 | Tabby refunds and cancellations follow Tabby's documentation. A payment that Tabby closed without collecting money no longer counts as paid. |
| QLT-01 | 45 request checks run before anything is saved, with the lengths the database allows and one rule for email addresses. The four old ones never ran. |
| QLT-02 | 174 new backend tests and 13 new frontend tests. What is sent to Geidea, Tamara and Tabby is compared with saved copies. |
| QLT-03 | The payment class (2,229 lines) is split by gateway and task; the largest part has 286. The cart went from 1,147 to 400 lines, the orders from 1,171 to 297 and 575, and the Tamara helper from 1,446 to 216. The checkout page has its steps and its summary in parts of their own. |
| QLT-04 | Every error has one format: `statusCode`, `message`, `errors` by field, and a reference number when it was unexpected. |
| QLT-05 | Gateway calls share their connections and can be cancelled. Once a gateway has answered, an order step is finished even when the page is closed. |
| QLT-06 | Removed: 125 files of the old site in `API/wwwroot`, the permanent user delete (deactivating stays), 10 unused components, 164 unused texts and 339 lines of styles. Another 102 files in that folder were not in git: public copies of Bootstrap and jQuery. The build has 0 warnings instead of 151. |
| QLT-07, 08 | Every sentence and notification has Arabic, also those the old site left in the database. A test fails when one is missing. Without a connection, each screen uses its own words. |
| ADM-36, SUS-06 | Three deletions that the live database refuses now say why: a promo code that an order or offer still names, a service offer that was bought, and an account with orders. An account with only alerts or notifications can be deleted. |

**API:** one error format, stricter checks, and `DELETE admin/users/{id}` is gone. New fields: `amountRequested` on service purchases, `normalPrice` on offers and their products. New columns stand at the end of the exports. Publish the API and the storefront together. **Settings:** none.

**Database:** `backend/sql/2026-12-money-columns.sql` changes ten columns from `float` to `decimal(18,2)`. The new API works before and after it, so there is no hurry. The old site and older copies of the API stop working the moment it has run. That is why the API never runs it by itself, and why it does nothing until a switch in it is set to 1. On the test copy it took about a second, and no total changed.

**Verified:** 621 backend tests (313 on a real test database) and 215 frontend tests, a full rebuild, and the production build of the shop. The database tests were repeated with the old and the new money columns, and on the structure of the live database. There, 294 of the 313 pass with every link on. The other 19 use test rows without a customer or an order, or first rebuild old columns; 14 of them pass without those links. The six scripts from batches 4 to 10 and the money script ran twice on that structure without an error. 13 payment runs with refunds and cancellations sent the same requests as before, except for the intended changes. The exports were compared line by line, and 94 screens as pictures. The checkout looks exactly the same after the split.

**Two gaps in my earlier checks:**
- The forms for new brands and combo offers were opened, but nothing new was saved, and the tests build their database from the code. So ADM-35 stayed hidden until the comparison with the live structure.
- In the test copy the links between tables were switched off, so deletions that the live database refuses looked fine. They are on now. 165 calls to the API, 33 calls with numbers that do not exist, and the 13 payment runs were repeated with them. Only the deletions above failed.

**Not verified:** the real gateways, above all a Tabby refund, and the live server and database. Nothing was run on them.

**For you to do, in this order:**
1. Make a backup and run the six earlier scripts in `backend/sql` on the live database. The export shows that they have not run there yet. The order is: `2026-12-order-refunds.sql`, `2026-12-stock-reservation.sql`, `2026-12-payment-references.sql`, `2026-12-promo-usage.sql`, `2026-12-checkout-key.sql`, `2026-12-return-window.sql`. Then publish the API and the storefront together.
2. Look once more for misuse of PAY-27: `SELECT OrderHeaderId, [Count] FROM orderDetails WHERE [Count] < 1`. The export had no such line.
3. Try one small real refund with Tabby, and check automatic capture there (question 12).
4. When the old site is switched off for good: make a backup, set the switch in the money script to 1, and run it.

**Left as it is:**
- The ten old orders (see the next entry) and the 19 old service purchases (question 17), and the VAT on delivery (question 15).
- Some details the gateways get are odd, as in the old site. Every Tabby customer has the same invented birthday. Tamara is told that delivery costs 0, although the total includes it. For a discounted service, Tabby and Tamara get the lower price and the discount as well. Geidea gets the whole phone number as the country code.
- The profit file shares a combo by what is in it today.
- `Images .zip` (110 MB, only on this computer) and `Images/services.zip` (4.7 MB, in git) are still in the API's `wwwroot`. Anyone who knows the address can download the second one. Delete them if you do not need them.
- Emails, exports, and the detail lines in the order history stay in English.

### Old orders, Arabic names and local runs (28 December 2026)

| ID | What changed |
|---|---|
| PAY-30 | A script, `backend/sql/2026-12-old-payment-words.sql`, gives eight of the ten old orders a payment status that the new version knows. 24, 25, 34 and 36 (Tabby), 136 and 137 (Tamara) and 164 (Geidea) become "Paid"; 111 (Tamara) becomes "Refunded". Nothing else about the orders changes, and each change is in the history of the order. 116 and 124 wait (see below). |
| CUS-28 | Some names were still in English on Arabic pages: products in the flash sale row of the home page, and brands on product cards, in quick view, in the search box and under "recently viewed". They are in Arabic now wherever an Arabic name exists. So are "Out of stock" on three pages and several labels for screen readers. I had missed these in phase 1 and in batch 13. |
| CUS-48 | The heart on the flash sale page saves the product. It did nothing before. |
| Local runs | `npm start` uses the API and the database on your own computer. Before, it used the hosted shop. Published builds have not changed. |
| CUS-50 | The chosen option is shown under the product name in the cart drawer, on the cart page and in the checkout, in Arabic and English. It is also in the summary of a return, the "order again" message, the messages about missing stock, the labels for screen readers and the item names sent to Tabby and Tamara. Confirmation, return pages, admin, emails and invoice already had it. When staff delete an option value, the line in a cart loses the name and says "out of stock". |

**API.** Two new optional fields on a cart line: `variantName` and `variantNameAr`. **Database.** No change; the script above is run by hand. **Settings.** None.

**Why 116 and 124 wait.** Tamara only "approved" them. An order is paid only once the shop has authorised it, and Tamara ends it after 72 hours otherwise.

**Independent review.** One of four planned reviewers finished, the one for the script. Its six points were checked against the code and led to clearer instructions in the script and one more test. The reviews of the effects, the Arabic names and the local setup were cut off.

**Verified.** 634 backend tests (326 of them on a database, with both kinds of money columns) and 222 frontend tests. The script ran on two copies of the data: eight orders changed, no other order did. After that only its comments changed. An order with three flavours went through cart, checkout, payment, confirmation, email, invoice, delivery and the return form with stand-ins for Tamara and mail; its admin page was opened too. For Tabby only the start of the payment ran. Phone at 320 and 375 px, desktop, Arabic, English and dark; nothing is wider than the screen.

**Not verified.** The real payment pages of Tabby and Tamara. Tamara allows 255 characters for a name and the shop sends at most 200; Tabby states no limit. The script never ran on your local or live database, and nobody has looked up the orders at Tabby or Tamara.

**For you to do.**
1. Look up 24, 25, 34 and 36 at Tabby, and 116 and 124 at Tamara. The top of the script says what to do with each answer.
2. Back up the live database and run the script by hand, best after the new version is published.
3. Afterwards 24, 25, 34, 36, 136, 137 and 164 are under "Ready to process". Use "Force complete" if the customer got the goods long ago, and "Force cancel" for 111. The script also says for which orders the stock count needs a correction by hand.
4. Correct misspelled option names in the admin, because customers now see them in the cart: "flavoe" (butter cups) and one "?Size".

### Tamara payments count once Tamara confirms them (28 December 2026)

| ID | What changed |
|---|---|
| PAY-31 | An order or service purchase paid with Tamara is "Paid" only when Tamara accepts our confirmation, or reports the payment as authorised or fully captured. Otherwise it stays "Pending": the customer sees "Payment not confirmed yet", no confirmation email goes out, and staff cannot ship. The shop keeps asking and tells staff once the time limit has passed. When Tamara ends the payment, the order is cancelled and its goods go back into the stock count. |
| PAY-31 | Staff can cancel or refund in full an order whose payment Tamara has declined or ended. Before, both were refused. |

**API, database, settings.** No change. The addresses Tamara calls and what the shop sends to Tamara are the same.

**Verified.** 642 backend tests and 222 frontend tests. The new ones fail with the old rule. Two tests of the gateways had failed once because Windows had reserved the port they picked; they now try another one. With a stand-in for Tamara: customer page in Arabic and English, shipping refused, one confirmation email after Tamara confirmed, cancelling after Tamara ended the payment.

**Not verified.** The real Tamara. Orders that are already marked "Paid" are not checked again: please look up 112, 113, 114, 125, 126 and 133 (question 17). If Tamara ended one of them, "Cancel order" closes it in the new admin. The old site keeps the old rule until the new version is published.

### Arabic offers and Arabic names in the admin (28 December 2026)

| ID | What changed |
|---|---|
| CUS-47 | On Arabic pages, combo offers and flash sales show their Arabic description, also in what search engines read. Where there is none, the English one is shown. |
| CUS-47 | The Arabic admin shows the Arabic names of products, categories, brands and services in: products, product page, reviews, stock alerts, service offers, service purchases, orders, returns, and the products of a flash sale or combo. Products sort by the name on screen, and the searches of these lists also find Arabic names. |
| CUS-47 | The text editor names its buttons, styles and link box in the language of the page. In Arabic the style menu no longer has its arrow on top of its text. |

**API.** New optional fields next to the English ones, nothing removed or renamed: `descriptionAr` for combos and flash sales, `titleAr`, `categoryNameAr`, `brandNameAr`, `productTitleAr` and `serviceTitleAr` in the staff answers. The product list also takes `sort=titleAr`. **Database, settings.** No change.

**Verified.** 644 backend tests and 224 frontend tests, and the changed screens in the browser: shop pages at 375 px in both languages, admin in Arabic, the editor in both.

**Not verified.** The returns page and the product search inside the offer forms were not opened in Arabic; they use the same code as the order page and the product list.

**For the owner to correct in the admin.** Combo 1 has its English and Arabic descriptions swapped, so each language now shows the other one. Flash sale 1 has Arabic text as its English name and description.

### New look, part 1: home, product, cart (28 December 2026)

Built from the drawings the owner approved: an offers shop in the brand green, with yellow deals and red only for discounts and low stock.

| Part | What changed |
|---|---|
| All shop pages | White page, green header with the search always visible on phones, white category row, one calm line instead of the moving text, plain green footer. Product cards are short and wide: photo on one side; name, rating, price and a plus button beside it. |
| Home | Photo banner with four small promotions, yellow deals block, category shortcuts, deal boxes, brands. Services, reviews, blog, newsletter, branches and the text for search engines stay. The floating finder button is gone here; a shortcut leads to the finder. |
| Product | On phones the photo stands beside the name and price, with the options right below. On desktop: photo, details and buy box in a row. An option shows the photo of its own variant. The end of a flash sale is shown only while exactly one sale runs, because prices do not say which sale they belong to. |
| Cart | All lines in one card. Popular products in stock that are not in the cart are suggested below. Total and checkout stay at the bottom on phones. |

**API, database, settings, price and stock rules.** No change.

**Verified.** 229 frontend tests (5 new) and 644 backend tests, production build. Home, product, cart, shop, offers and finder at 320, 375, 430, 768, 1024, 1366 and 1920 px without sideways scrolling; home, product and cart in both languages, and in dark mode on phones. Adding to the cart and removing from it in the browser.

**Not verified.** A running flash sale and running combos on screen: the test data has none, so only automated tests cover the countdown. Dark mode on desktop. The blog photos come from another website and did not load in the test browser.

**Different from the drawings.** The cart has no old prices or "You save", because the API does not send them for cart lines. "4 payments of AED x" is "Split with Tabby or Tamara", because nothing in the shop confirms the plan or amount.

**Next.** The other customer pages and the admin.

### New look, changes after the first version (28 December 2026)

Chosen by the owner after seeing part 1.

| Part | What changed |
|---|---|
| Colours | Darker green for the header, buttons, links and footer, and a softer yellow. The colours are shared, so the admin has the darker green too. |
| Product cards | Photo on top, name and price below. On phones two in a row, on a desktop five (four next to the shop filters, six on very wide screens). |
| Product page | On phones the photo is about twice as large, with the small photos beside it and the name and price below. |
| Round WhatsApp and call buttons | They hide while the visitor scrolls down and return on the way up or at the top. A button reached with the keyboard stays. |
| Speed | The first four photos of the shop and offers lists load straight away. |

**API, database, settings, price and stock rules.** No change.

**Verified.** 230 frontend tests (1 new) and the production build. Two dark mode tests had the old green typed in; they now read it from the colour settings. Home, product, shop, cart and offers at seven widths from 320 to 1920 px: no sideways scrolling, every price on one line. The round buttons in the browser on phone and desktop.

**Not verified.** The admin pages were not opened with the darker green. The backend tests were not run again, because no backend file changed.

### Home page changes asked for by the owner (28 December 2026)

| Part | What changed |
|---|---|
| Category boxes | Larger boxes in dark green, mint and yellow. Each product has a larger photo, its name, its price and the old price when it is reduced. "View all" is a clear button. |
| Banner | The panel with the words has its own colour per photo: dark green with a yellow title, yellow for snacks, mint for services. |
| Brands row | Removed from the home page. The "Brands" shortcut led to that row, so an "Offers" shortcut takes its place. The shop page still has the brand filter. |

**API, database, settings, price and stock rules.** No change.

**Verified.** 230 frontend tests and the production build. The home page at seven sizes from 320 to 1920 px, in Arabic and English, with dark mode on a phone: no sideways scrolling and no box title cut off.

**Not verified.** Dark mode on a desktop, and the banner colours during a running flash sale or combo, because the test data has none.

### Home page, larger and better organised (28 December 2026)

| Part | What changed |
|---|---|
| How to choose | New large section for the supplement finder: three steps and four goals that open the finder with the goal filled in. The new look had left only a small shortcut to it. |
| Why shop with us | The four reasons moved out of the small text at the bottom into a section of their own with large icons. |
| Shop by category | Shortcuts are large coloured tiles with a title. |
| Titles and spacing | Section titles are larger with a yellow line, there is more space between sections, and small texts in services, blog and reviews are larger. |
| Order | Categories, deals, how to choose, favourites, category boxes, combos, buy again, goals, offers and new arrivals, departments, newsletter, services, why us, reviews, blog, branches. The fullest department opens first. |

**API, database, settings, price and stock rules.** No change.

**Verified.** 231 frontend tests (1 new) and the production build. The home page at 320 to 1920 px in Arabic and English, dark mode on phone and desktop, and a tap on a goal opening the finder.

**Not verified.** Running flash sales and combos (the test data has none), and the blog photos, which come from another website and did not load in the test browser.

### New look undone (28 December 2026)

The owner asked to undo the whole new look. The four sections above no longer describe the shop: every frontend file is back to the version before "New look, part 1" (commit 8989558). The new look stays in the git history (commits d0a64ca, 3a9c918, 765c9f6 and 36eb076). All earlier fixes stay, and the API and the database were never part of it.

### "How to choose" back on the home page (30 December 2026)

The owner asked for this one section of the undone new look. It sits between the hot deals and the favourites: three steps, a "Start now" button and four goals that open the supplement finder with the goal filled in. It uses the colours of the current look. Nothing else from the new look came back, and the floating finder box stays.

**API, database, settings, price and stock rules.** No change.

**Verified.** 242 frontend tests (1 new) and the production build. The section at eight sizes from 320 to 1920 px, in Arabic and English, with dark mode on phone and desktop, and a tap on a goal opening the finder in both languages.

**Shorter on phones (same day, asked for by the owner).** Below 640 px the section shows the title, one line of text, the button and four small goal tiles; the three steps and the goal descriptions show from 640 px up. Its height at 390 px in Arabic went from 827 to 324 px. Checked at 320 to 430 px in Arabic and English: every goal name fits and every tap area is at least 44 px. 242 frontend tests and the production build pass.

### "Why shop with us" back on the home page (30 December 2026)

The owner asked for this section of the undone new look too. It sits between the wellness services and the reviews: original products, delivery, prices and advice, each with its own coloured icon, in the colours of the current look. The same four texts moved up from "More about shopping with us" at the bottom, so they are not shown twice.

**API, database, settings, price and stock rules.** No change.

**Verified.** 243 frontend tests (1 new) and the production build. The section at eight sizes from 320 to 1920 px, in Arabic and English, with dark mode on phone and desktop.

**Dark mode (fixed the same day).** The "Book now" buttons on the home page had white text on a pale colour. They now use the strong button colours in dark mode (contrast 4.9 to 5.3). The category labels on the blog cards and the icon of the chosen goal had the same fault and now have dark text. A button check on eight shop pages in dark mode found one other low value: the white icon on the green WhatsApp button (2.9), which is WhatsApp's own colour pair.

### "Visit our branches" larger and clearer (30 December 2026)

Asked for by the owner. The section shows the wide photo of the shop instead of a tall one that was cropped to an empty wall. Title, branch names, addresses and buttons are larger, and addresses are no longer cut off. On phones a round directions button sits beside each address. The Arabic count reads "فرعان في أبوظبي" instead of "2 فرع في أبوظبي", also on the product page.

**API, database, settings, price and stock rules.** No change.

**Verified.** 245 frontend tests (2 new since the last entry) and the production build. The section at nine sizes from 320 to 1920 px, in Arabic and English, with dark mode on phone and desktop.

### "Shop by category" back on the home page (30 December 2026)

Asked for by the owner. Eight tiles right under the banner: the four departments with a photo, then combos, offers, wellness services and the supplement finder with a coloured icon. The colours are those of the current look.

**API, database, settings, price and stock rules.** No change.

**Verified.** 246 frontend tests (1 new) and the production build. The tiles at eight widths from 320 to 1920 px, in Arabic and English, with dark mode on phone and desktop, and a tap on a department opening its products.

**New colours for "How to choose" (30 December 2026).** Asked for by the owner. The dark green block is now a light mint, blue and violet surface, and each step and goal has its own colour. Dark mode uses the dark versions of the same colours. Lowest measured contrast: 4.9. 246 frontend tests and the production build pass; checked at eight sizes in Arabic and English.

### CUS-61: nutrition facts pictures (30 December 2026)

Reported by the owner. The old site marked 11 pictures with `INFO_IMAGE` (nutrition facts and ingredients). The new shop never showed them to customers. The admin showed them first among the product photos, with the "Main" badge and the code word as a label. An info picture uploaded in the new admin without a label was saved as a normal photo.

- **Product page.** A "Nutrition facts" part below the details shows these pictures, apart from the photos. A picture whose file is missing is left out.
- **Admin.** Info pictures have their own group, without the "Main" badge or the code word. "Use as product photo" moves one back to the photos.
- **Server.** An info picture uploaded without a label is marked as one, and an info picture never becomes the main photo.

**API.** One added field, `infoImageUrls`, on the product detail answer, approved by the owner. **Database, settings, price and stock rules.** No change.

**Verified.** 667 backend tests (3 new), 248 frontend tests (2 new) and the production build. The API answer for the marked products in the test copy. The section at 320, 390 and 1366 px, in Arabic and English, with dark mode on desktop, a product whose file is missing, and the admin page in both languages. Upload, delete and "Use as product photo" are covered by tests, not clicked in the browser.

### Chat button on the other side (30 December 2026)

Asked for by the owner. The live chat button stands across from the call and WhatsApp buttons: on the right in Arabic, on the left in English. On the home and shop pages it goes above "Find your supplement", which uses the same corner. From 640 px wide the chat window opens on that side too; on phones it still fills the screen.

**API, database, settings, price and stock rules.** No change.

**Verified.** 282 frontend tests (1 new) and the production build. The button on the home, shop and product pages from 320 to 1366 px, in Arabic and English, with nothing on top of it.

### Chat alert in the admin top bar (31 December 2026)

Asked for by the owner. A chat icon stands beside the bell on every admin page and opens the live chat. When a customer message is waiting it turns red, moves a little and shows the number of unread chats. Before, the number was only in the side menu, which is closed on phones.

**API, database, settings, price and stock rules.** No change; it uses the unread count the live chat already had.

**Verified.** 283 frontend tests (1 new) and the production build. The top bar from 320 to 1366 px, in Arabic and English, light and dark, with a pretend count. Not checked with a real message sent from the shop.

**Also in the shop (31 December 2026).** Asked for by the owner. Admins and employees see the same chat icon in the shop header. It checks the unread count every ten seconds and does not make staff "online" for customers; that still needs the admin area open. Customers and guests do not get the icon. On phones under 430 px wide, the dark mode button leaves the header for staff only (it is also in the menu), so that the icons fit beside the back arrow. No change to the API or database. Verified: 285 frontend tests (2 new), the production build, and the header from 320 to 1366 px as staff and at 390 px as a guest, with a pretend count.

**Sound in the shop too (31 December 2026).** Asked for by the owner. Staff on the shop pages hear the same two tones for each new customer message, within about ten seconds and only in the tab they are looking at. Messages that were already waiting when the page opened make no sound. The sound button on the live chat page turns it off in both places. No change to the API or database. Verified: 285 frontend tests, the production build, and the tones in the browser with pretend messages, with the sound on and off.

**No "away" message for customers (31 December 2026).** Asked for by the owner. When no staff are online, the chat window no longer says so. It always greets with "Hi, how can we help?" and says "Write to us and we'll reply here", without the empty circle. "Online now" with the green dot still shows when staff are there. No change to the API or database. Verified: 286 frontend tests (1 new), the production build, and the window at 320, 390 and 1366 px in both languages.

**"Online now" removed too (31 December 2026).** Asked for by the owner. The chat window is the same whether or not staff are there: one greeting, one introduction, "Send message" and the WhatsApp button. The live chat page in the admin no longer says that customers see staff online. The API still sends the online state; the shop does not use it. Verified: 286 frontend tests, the production build, and the window at 320, 390 and 1366 px in both languages.
