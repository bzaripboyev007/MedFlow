#!/bin/sh
# MedFlow.Tests uchun alohida baza (testlar uni har safar tozalaydi, medflow_dev ga tegmaydi).
set -e
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres <<SQL
CREATE DATABASE medflow_test OWNER "$POSTGRES_USER";
SQL
