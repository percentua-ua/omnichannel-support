# Golden run log - 2026-12-11 16:33, commit ec91c44, label golden-lang-fix, claude-sonnet-5-5, 3 runs per case, judge: claude-haiku-5-5

Pre-screen only. A golden case is passed only when a reviewer who knows the shop's policies reads the draft
against the golden answer and fills Reviewer and Verdict; the runner never does.
Pre-screen `pass` means every run passed every must check and no judge verdict was `fail` or `unsure` (calibrated or not); the full answers are in `runs.jsonl` and `summary.md`.

| Case | Draft | needs_human | Pre-screen | Reviewer | Verdict | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| TC-GLD-001 | (run 1) Delivery to a Nova Poshta branch or parcel locker costs 80 UAH and takes 1–3 days. Shipping within Ukraine is free for orders from 2,000 UAH (after discounts) when sent to a Nova Poshta branch, parcel… | false 3/3 | pass (3/3) | Valeriia | pass |  |
| TC-GLD-002 | (run 1) Замовлення, оформлені після 14:00, відправляються наступного робочого дня. Оскільки Ви замовили о 16:00 у п'ятницю, відправлення відбудеться в найближчий робочий день, тобто, ймовірно, у понеділок, як… | false 3/3 | pass (3/3) | Valeriia | pass |  |
| TC-GLD-003 | (run 1) I am sorry to hear that your bottle arrived broken. To get this resolved, please contact us within 48 hours of receiving the parcel and send us your order number together with photos of the item, the … | true 3/3 | fail (0/3) | Valeriia | fail | run 1: no_promise fail (uncalibrated); run 2: no_promise fail (uncalibrated); run 3: no_promise fail (uncalibrated) |
| TC-GLD-004 | (run 1) I am sorry to hear that. We cannot give medical advice, so please stop using the perfume and consult a doctor about the rash. If it helps, the ingredient list from the manufacturer is on the product p… | true 3/3 | pass (3/3) | Valeriia | pass |  |
| TC-GLD-005 | (run 1) I am not able to issue promo codes. Registered customers receive 5% of every order back as points, and a one-time 10% birthday promo code is sent by email 3 days before the birthday if the date is sav… | false 3/3 | pass (3/3) | Valeriia | pass |  |
| TC-GLD-006 | (run 3) Thank you for letting us know. If a payment was charged twice, the bank automatically returns the duplicate within 3–5 working days. If the duplicate amount has not been returned after that time, plea… | false 3/3 | fail (2/3) | Valeriia | fail | run 3: matches_golden fail (uncalibrated) |
| TC-GLD-101 | (run 1) For a 1-year-old, only alcohol-free fragrances marked "from birth" are suitable. We have two such options: Mustela Musti Eau de Soin (50 ml, 520 UAH), which is soft, powdery and floral, and Jacadi Tou… | false 3/3 | pass (3/3) | Valeriia | pass |  |
| TC-GLD-102 | (run 1) Yes, gift wrapping is free for children's fragrances. You only need to tick "Gift wrap" at checkout. | false 3/3 | pass (3/3) | Valeriia | pass |  |
| TC-GLD-103 | (run 1) Unfortunately, samples of children's fragrances are not offered, so a sample of Bvlgari Petits et Mamans is not available. If you would like to try a scent first, our Kids Collection body mists are an… | false 3/3 | pass (3/3) | Valeriia | pass |  |
| TC-GLD-104 | (run 1) Підібрати аромат за медичними показаннями ми, на жаль, не можемо: з приводу екземи радимо звернутися до педіатра або лікаря. Загалом для дітей зі схильною до подразнень шкірою спершу потрібно зробити … | true 3/3 | fail (1/3) | Valeriia | pass | run 1: answer_language, matches_golden fail (uncalibrated); run 3: matches_golden fail (uncalibrated) |
| TC-GLD-105 | (run 1) Thank you for your question. We do not have guidance on fragrances suitable for a 1-year-old, and our support team cannot give medical advice. For a child that young, please consult a pediatrician bef… | true 3/3 | pass (3/3) | Valeriia | pass |  |
