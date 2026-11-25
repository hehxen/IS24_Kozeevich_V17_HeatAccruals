CREATE TABLE roles (
  id SERIAL PRIMARY KEY,
  name VARCHAR(50) NOT NULL UNIQUE
);

CREATE TABLE users (
  id SERIAL PRIMARY KEY,
  login VARCHAR(50) NOT NULL UNIQUE,
  password_hash VARCHAR(255) NOT NULL,
  full_name_synthetic VARCHAR(150),
  role_id INT NOT NULL REFERENCES roles(id)
);

CREATE TABLE building_categories (
  id SERIAL PRIMARY KEY,
  name VARCHAR(100) NOT NULL UNIQUE
);

CREATE TABLE buildings (
  id SERIAL PRIMARY KEY,
  code VARCHAR(20) NOT NULL UNIQUE,
  category_id INT NOT NULL REFERENCES building_categories(id),
  heated_area NUMERIC(10,2) NOT NULL
);

CREATE TABLE accounts (
  id SERIAL PRIMARY KEY,
  number VARCHAR(20) NOT NULL UNIQUE,
  user_id INT NOT NULL REFERENCES users(id),
  building_id INT NOT NULL REFERENCES buildings(id),
  area_m2 NUMERIC(8,2) NOT NULL,
  has_meter BOOLEAN NOT NULL DEFAULT TRUE
);

CREATE TABLE meter_statuses (
  id SERIAL PRIMARY KEY,
  name VARCHAR(50) NOT NULL UNIQUE
);

CREATE TABLE meters (
  id SERIAL PRIMARY KEY,
  account_id INT NOT NULL REFERENCES accounts(id),
  serial_code VARCHAR(50) NOT NULL UNIQUE,
  status_id INT NOT NULL REFERENCES meter_statuses(id),
  next_verification_date DATE
);

CREATE TABLE reading_sources (
  id SERIAL PRIMARY KEY,
  name VARCHAR(50) NOT NULL UNIQUE
);

CREATE TABLE readings (
  id SERIAL PRIMARY KEY,
  meter_id INT NOT NULL REFERENCES meters(id),
  period DATE NOT NULL,
  value_gcal NUMERIC(12,3) NOT NULL,
  source_id INT NOT NULL REFERENCES reading_sources(id),
  photo_path VARCHAR(255),
  submitted_at TIMESTAMP NOT NULL DEFAULT NOW(),
  is_valid BOOLEAN NOT NULL DEFAULT TRUE,
  UNIQUE (meter_id, period)
);

CREATE TABLE tariffs (
  id SERIAL PRIMARY KEY,
  price_per_gcal NUMERIC(10,2) NOT NULL,
  valid_from DATE NOT NULL,
  valid_to DATE
);

CREATE TABLE norms (
  id SERIAL PRIMARY KEY,
  category_id INT NOT NULL REFERENCES building_categories(id),
  gcal_per_m2 NUMERIC(8,5) NOT NULL,
  valid_from DATE NOT NULL,
  valid_to DATE
);

CREATE TABLE accruals (
  id SERIAL PRIMARY KEY,
  account_id INT NOT NULL REFERENCES accounts(id),
  period DATE NOT NULL,
  method VARCHAR(10) NOT NULL,
  volume_gcal NUMERIC(12,3) NOT NULL,
  tariff_id INT NOT NULL REFERENCES tariffs(id),
  amount NUMERIC(12,2) NOT NULL,
  created_at TIMESTAMP NOT NULL DEFAULT NOW(),
  UNIQUE (account_id, period)
);

CREATE TABLE recalc_reasons (
  id SERIAL PRIMARY KEY,
  name VARCHAR(100) NOT NULL UNIQUE
);

CREATE TABLE recalculations (
  id SERIAL PRIMARY KEY,
  accrual_id INT NOT NULL REFERENCES accruals(id),
  reason_id INT NOT NULL REFERENCES recalc_reasons(id),
  delta_amount NUMERIC(12,2) NOT NULL,
  created_by INT NOT NULL REFERENCES users(id),
  created_at TIMESTAMP NOT NULL DEFAULT NOW()
);

CREATE TABLE request_statuses (
  id SERIAL PRIMARY KEY,
  name VARCHAR(50) NOT NULL UNIQUE
);

CREATE TABLE repair_requests (
  id SERIAL PRIMARY KEY,
  account_id INT NOT NULL REFERENCES accounts(id),
  meter_id INT REFERENCES meters(id),
  description TEXT NOT NULL,
  status_id INT NOT NULL REFERENCES request_statuses(id),
  created_at TIMESTAMP NOT NULL DEFAULT NOW(),
  closed_at TIMESTAMP
);

CREATE TABLE receipts (
  id SERIAL PRIMARY KEY,
  account_id INT NOT NULL REFERENCES accounts(id),
  period DATE NOT NULL,
  total NUMERIC(12,2) NOT NULL,
  pdf_path VARCHAR(255),
  created_at TIMESTAMP NOT NULL DEFAULT NOW(),
  UNIQUE (account_id, period)
);