# User stories

People: the **cashier** charges, the **supervisor** answers for the money and the **auditor** checks it.

Each story names the test that proves it. If the test disappears, the build fails.

## 1. Charge without internet

As a cashier, I want to charge when the internet fails, so the queue does not stop.

- Given no connection, when I press Pay, then the payment is saved on the device.
- When the connection returns, then the saved payments are sent in order.
- Proof: `Offline_payments_are_sent_in_order_and_once`
- Proof: `it opens and sells with the network really cut, and sends later`

## 2. Never charge twice

As a customer, I want to pay once, even if the cashier taps twice or the answer is lost.

- Given a payment that already arrived, when it is sent again, then the money does not move.
- Proof: `A_payment_is_charged_once_even_if_it_is_sent_twice`
- Proof: `The_same_payment_sent_at_the_same_time_is_charged_once`
- Proof: `A_lost_answer_never_charges_twice`

## 3. Survive a power cut

As a cashier, I want to find my payments after the power returns.

- Given a payment not sent yet, when the page closes at any moment, then it is sent when the page opens.
- Proof: `Payments_saved_before_a_power_cut_are_sent_after_it`
- Proof: `reloading again and again loses nothing and piles up nothing`

## 4. Limit the risk without the bank

As a supervisor, I want limits for cards while the bank cannot approve them.

- Up to 500.00 for each card payment and 2,000.00 waiting. Cash has no such limit.
- Proof: `Offline_cards_have_a_limit_but_cash_does_not`

## 5. Give a second look

As a supervisor, I want doubtful payments to wait for me, so we do not lose a good customer.

- Given a card payment above 3,000.00, then it goes on hold instead of being declined.
- Proof: `A_doubtful_payment_waits_for_a_person`

## 6. Return money

As a supervisor, I want to return all or part of a payment, and change my mind.

- Only a supervisor can do it. The total never exceeds what was paid.
- There are four seconds to undo it.
- Proof: `Only_a_supervisor_can_return_money`
- Proof: `Nobody_gets_back_more_than_they_paid`
- Proof: `A_refund_can_be_undone_before_it_leaves`

## 7. Close the day

As a supervisor, I want to compare the cash with the sales, so a missing note is noticed.

- Proof: `The_day_closes_with_the_cash_that_should_be_there`
- Proof: `a missing note is noticed when the day closes`

## 8. Trust the log

As an auditor, I want to know if someone changed the history, and where.

- Proof: `A_changed_entry_is_found`
- Proof: `A_removed_entry_is_found`
- Proof: `the log catches a changed past`

## 9. Stop a stolen device

As a supervisor, I want to block a lost device without losing its payments.

- Proof: `A_stolen_device_stops_charging_until_it_is_unblocked`
- Proof: `A_blocked_device_keeps_its_payments_until_it_is_unblocked`

## 10. Use it on any device and in any language

As a visitor, I want to use it on a phone, with a keyboard or with my browser translating the page.

- Proof: `it works after the browser translates the page`
- Proof: `fits, reads well and has no accessibility faults`

## Out of scope

Real cards, real accounts, receipts by email and several shops. This is a demonstration with sample data.
